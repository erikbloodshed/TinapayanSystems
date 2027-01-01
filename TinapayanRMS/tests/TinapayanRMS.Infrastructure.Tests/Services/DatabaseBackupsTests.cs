using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Services;

/// <summary>
/// Real backups and restores by pg_dump and pg_restore, of a database of each test's own (ThrowawayDatabase) into a
/// folder of its own under ProgramData, set up as the app's is. In the database collection, so they run one at a time with the other database tests: a restore
/// clears every pooled connection.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public sealed class DatabaseBackupsTests(DatabaseFixture fixture) : IAsyncDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanRMS", "Test Backups", Guid.NewGuid().ToString("N"));

    private ThrowawayDatabase _database = null!;
    private DatabaseBackups _backups = null!;

    [Before(Test)]
    public async Task CreateDatabaseAsync()
    {
        _database = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation);
        _backups = new DatabaseBackups(_database.CreateDbContextFactory(), _folder);
    }

    public async ValueTask DisposeAsync()
    {
        _backups.Dispose();
        await _database.DisposeAsync();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Test]
    [SupportedOSPlatform("windows")]
    public async Task A_backup_is_written_to_a_folder_only_this_windows_user_and_the_administrators_can_use()
    {
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        var folder = new DirectoryInfo(_folder).GetAccessControl();
        folder.AreAccessRulesProtected.Should().BeTrue("ProgramData's own entries let every Windows user read and make files");
        folder.GetOwner(typeof(SecurityIdentifier)).Should().Be(CurrentUser);
        Accounts(Rules(folder)).Should().BeEquivalentTo([CurrentUser, Sid(WellKnownSidType.LocalSystemSid), Sid(WellKnownSidType.BuiltinAdministratorsSid)]);
        Accounts(Rules(new FileInfo(backup.Path).GetAccessControl())).Should().NotContain(Sid(WellKnownSidType.BuiltinUsersSid));
    }

    [Test]
    [SupportedOSPlatform("windows")]
    public void The_folder_made_before_any_backup_is_only_this_windows_users()
    {
        _backups.EnsureFolder();

        Accounts(Rules(new DirectoryInfo(_folder).GetAccessControl())).Should().Contain(CurrentUser).And.NotContain(Sid(WellKnownSidType.BuiltinUsersSid));
        _backups.List().Should().BeEmpty("making the folder takes no backup");
    }

    // Until 2026-12-04 the app gave every Windows user Modify on the folder: its owner's next backup takes that away, from
    // the files already in it too.
    [Test]
    [SupportedOSPlatform("windows")]
    public async Task A_folder_open_to_every_windows_user_is_made_private_by_the_next_backup()
    {
        var directory = Directory.CreateDirectory(_folder);
        var open = directory.GetAccessControl();
        open.AddAccessRule(new FileSystemAccessRule(
            Sid(WellKnownSidType.BuiltinUsersSid), FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        directory.SetAccessControl(open);
        var earlier = Path.Combine(_folder, BackupRules.FileNameFor(_database.Name, BackupKind.Manual, DateTime.Now.AddDays(-1)));
        await File.WriteAllTextAsync(earlier, "an earlier backup", Cancellation);
        Accounts(Rules(new FileInfo(earlier).GetAccessControl())).Should().Contain(Sid(WellKnownSidType.BuiltinUsersSid), "it is open to begin with");

        await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        Accounts(Rules(new DirectoryInfo(_folder).GetAccessControl())).Should().NotContain(Sid(WellKnownSidType.BuiltinUsersSid));
        Accounts(Rules(new FileInfo(earlier).GetAccessControl())).Should().NotContain(Sid(WellKnownSidType.BuiltinUsersSid));
    }

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier CurrentUser => WindowsIdentity.GetCurrent().User!;

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier Sid(WellKnownSidType type) => new(type, null);

    [SupportedOSPlatform("windows")]
    private static List<FileSystemAccessRule> Rules(FileSystemSecurity security) =>
        [.. security.GetAccessRules(true, true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>()];

    [SupportedOSPlatform("windows")]
    private static IEnumerable<IdentityReference> Accounts(IEnumerable<FileSystemAccessRule> rules) =>
        rules.Where(rule => rule.AccessControlType == AccessControlType.Allow).Select(rule => rule.IdentityReference).Distinct();

    [Test]
    public async Task A_backup_is_written_to_the_folder_and_listed()
    {
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        File.Exists(backup.Path).Should().BeTrue();
        backup.Kind.Should().Be(BackupKind.Manual);
        backup.SizeBytes.Should().BeGreaterThan(0);
        Path.GetFileName(backup.Path).Should().StartWith(_database.Name + "_").And.EndWith("_manual.backup");
        _backups.List().Should().ContainSingle().Which.Path.Should().Be(backup.Path);
    }

    [Test]
    public async Task A_backup_leaves_only_itself_in_the_folder()
    {
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        Directory.GetFiles(_folder).Should().ContainSingle().Which.Should().Be(backup.Path, "the partial file it was written to has taken its name");
    }

    /// <summary>
    /// What another Windows user, or a lost pgpass.conf, comes to. Asked to prompt, pg_dump waits on a console nobody can see
    /// for ever; this one's timeout only keeps a regression from hanging the test run, as it would hang the app's backups.
    /// </summary>
    [Test]
    public async Task With_no_password_to_be_had_a_backup_fails_at_once_and_says_why()
    {
        var noPassword = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Passfile = Path.Combine(_folder, "no such file.conf") };
        using var backups = new DatabaseBackups(new SharedTransactionDbContextFactory(noPassword.ConnectionString), _folder, toolTimeout: TimeSpan.FromSeconds(30));

        var backUp = () => backups.BackUpAsync(BackupKind.Manual, Cancellation);

        (await backUp.Should().ThrowAsync<PostgresToolException>()).Which.Error.Should().Contain("no password supplied");
        Directory.GetFiles(_folder).Should().BeEmpty("nothing of it is left behind");
    }

    /// <summary>
    /// pg_dump waits for as long as a table it needs is held, and nothing else ends that wait. What it left isn't a backup,
    /// and it holds no one up. The timeout is short only for the hang: the next backup, on the same instance since the turn
    /// it lets go of is that instance's, gets a minute, as a real pg_dump on a slow CI runner took longer than 3 seconds.
    /// </summary>
    [Test]
    public async Task A_tool_that_hangs_is_stopped_and_lets_the_next_backup_through()
    {
        var today = new DateTime(2026, 10, 3, 8, 0, 0);
        using var backups = new DatabaseBackups(_database.CreateDbContextFactory(), _folder, toolTimeout: TimeSpan.FromSeconds(3));
        await using (var holder = _database.CreateDbContext())
        {
            await using var holding = await holder.Database.BeginTransactionAsync(Cancellation);
            await holder.Database.ExecuteSqlRawAsync("LOCK TABLE raw_material_categories IN ACCESS EXCLUSIVE MODE", Cancellation);

            var backUp = () => backups.BackUpDailyIfDueAsync(today, Cancellation);

            await backUp.Should().ThrowAsync<TimeoutException>();
            backups.List().Should().BeEmpty("what it wrote before it was stopped is not a backup");
        }

        backups.ToolTimeout = TimeSpan.FromMinutes(1);
        var next = await backups.BackUpDailyIfDueAsync(today, Cancellation);

        next.Should().NotBeNull("the one that was stopped was not the day's backup, and let go of its turn");
        backups.List().Should().ContainSingle().Which.Path.Should().Be(next!.Path);
    }

    [Test]
    public async Task A_partial_file_isnt_a_backup_its_name_isnt_reused_and_it_goes_once_its_old()
    {
        Directory.CreateDirectory(_folder);
        var today = new DateTime(2026, 10, 3, 8, 0, 0);
        var name = BackupRules.FileNameFor(_database.Name, BackupKind.Automatic, today);
        var abandoned = Path.Combine(_folder, name + BackupRules.PartialSuffix);
        var stillBeingWritten = Path.Combine(_folder, BackupRules.FileNameFor(_database.Name, BackupKind.Manual, today) + BackupRules.PartialSuffix);
        await File.WriteAllTextAsync(abandoned, "cut short", Cancellation);
        File.SetLastWriteTimeUtc(abandoned, DateTime.UtcNow.AddDays(-2));
        await File.WriteAllTextAsync(stillBeingWritten, "in another copy of the application", Cancellation);

        _backups.List().Should().BeEmpty("neither reads as a backup");
        (await _backups.NewestAsync(Cancellation)).Should().BeNull();

        var taken = await _backups.BackUpDailyIfDueAsync(today, Cancellation);

        taken.Should().NotBeNull("a file cut short is not the day's backup");
        Path.GetFileName(taken!.Path).Should().NotBe(name, "that name was in use");
        File.Exists(abandoned).Should().BeFalse("nothing will ever finish it");
        File.Exists(stillBeingWritten).Should().BeTrue("another copy of the application may still be writing it");
    }

    [Test]
    [SupportedOSPlatform("windows")]
    public async Task A_copy_that_doesnt_finish_leaves_the_file_it_would_replace_as_it_was()
    {
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        var stick = Directory.CreateTempSubdirectory("backup-stick-").FullName;
        try
        {
            var destination = Path.Combine(stick, Path.GetFileName(backup.Path));
            await File.WriteAllTextAsync(destination, "yesterday's", Cancellation);

            // Cut short once it has started writing: another program has locked the backup, so the copy opens it, and its
            // partial file beside the destination, but can't read it.
            await using (var locked = new FileStream(backup.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                locked.Lock(0, locked.Length);
                var cutShort = () => _backups.CopyToAsync(backup, destination, Cancellation);

                await cutShort.Should().ThrowAsync<IOException>();
                locked.Unlock(0, locked.Length);
            }

            (await File.ReadAllTextAsync(destination, Cancellation)).Should().Be("yesterday's");
            Directory.GetFiles(stick).Should().ContainSingle("nothing of the copy is left behind");

            // Cancelled as it waits for its turn, it writes nothing at all.
            var cancelled = () => _backups.CopyToAsync(backup, destination, new CancellationToken(canceled: true));

            await cancelled.Should().ThrowAsync<OperationCanceledException>();
            (await File.ReadAllTextAsync(destination, Cancellation)).Should().Be("yesterday's");

            await _backups.CopyToAsync(backup, destination, Cancellation);

            new FileInfo(destination).Length.Should().Be(backup.SizeBytes, "a copy that finishes replaces it");
            Directory.GetFiles(stick).Should().ContainSingle();
        }
        finally
        {
            Directory.Delete(stick, recursive: true);
        }
    }

    /// <summary>
    /// The day's backup is copied to the second folder from the background while Settings may be copying one there, and two
    /// copies to one file at once fought over its partial file: so a copy takes its turn, as backups and restores do. The
    /// backup under way here is held up by a lock until the tools' timeout stops it, so a copy that didn't wait would be
    /// done long before it.
    /// </summary>
    [Test]
    public async Task A_copy_waits_its_turn_behind_a_backup_under_way()
    {
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        using var backups = new DatabaseBackups(_database.CreateDbContextFactory(), _folder, toolTimeout: TimeSpan.FromSeconds(3));
        var stick = Directory.CreateTempSubdirectory("backup-stick-").FullName;
        try
        {
            var destination = Path.Combine(stick, Path.GetFileName(backup.Path));
            await using (var holder = _database.CreateDbContext())
            {
                await using var holding = await holder.Database.BeginTransactionAsync(Cancellation);
                await holder.Database.ExecuteSqlRawAsync("LOCK TABLE raw_material_categories IN ACCESS EXCLUSIVE MODE", Cancellation);
                var heldUp = backups.BackUpAsync(BackupKind.Manual, Cancellation);
                await UntilABackupWaitsForALockAsync(heldUp);

                await backups.CopyToAsync(backup, destination, Cancellation);

                heldUp.IsCompleted.Should().BeTrue("the copy waited for the backup under way to let go of its turn");
                var stopped = () => heldUp;
                await stopped.Should().ThrowAsync<TimeoutException>();
            }

            new FileInfo(destination).Length.Should().Be(backup.SizeBytes, "the copy went through once it had its turn");
        }
        finally
        {
            Directory.Delete(stick, recursive: true);
        }
    }

    [Test]
    public async Task The_newest_backup_is_the_one_just_taken()
    {
        (await _backups.NewestAsync(Cancellation)).Should().BeNull("there are none yet");

        await _backups.BackUpDailyIfDueAsync(new DateTime(2026, 10, 2, 8, 0, 0), Cancellation);
        var newest = await _backups.BackUpDailyIfDueAsync(new DateTime(2026, 10, 3, 8, 0, 0), Cancellation);

        (await _backups.NewestAsync(Cancellation))!.Path.Should().Be(newest!.Path);
    }

    [Test]
    public async Task A_backup_says_which_database_it_is_of_and_when_it_was_taken()
    {
        // The listing gives the time to the second.
        var before = DateTime.Now.AddSeconds(-1);
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        var header = await _backups.InspectAsync(backup, Cancellation);

        header.DatabaseName.Should().Be(_database.Name);
        header.TakenAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.Now);
    }

    [Test]
    public async Task A_restore_puts_the_data_back_as_it_was_after_a_safety_backup()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");

        var restored = await _backups.RestoreAsync(backup, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("Breads");
        restored.UpdatesApplied.Should().Be(0);
        restored.SafetyBackup.Kind.Should().Be(BackupKind.BeforeRestore);
        File.Exists(restored.SafetyBackup.Path).Should().BeTrue();

        // The safety backup is the data from just before: Cakes comes back with it.
        await _backups.RestoreAsync(restored.SafetyBackup, Cancellation);
        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
    }

    [Test]
    public async Task Start_Over_empties_the_database_after_a_safety_backup_that_brings_it_back()
    {
        await AddCategoryAsync("Breads");
        await using (var dbContext = _database.CreateDbContext())
        {
            dbContext.SubRecipeRoles.Add(new SubRecipeRole { Name = "Glaze" });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var safety = await _backups.StartOverAsync(Cancellation);

        (await CategoryNamesAsync()).Should().BeEmpty();
        await using (var dbContext = _database.CreateDbContext())
        {
            var roles = await dbContext.SubRecipeRoles.Select(r => r.Name).ToListAsync(Cancellation);
            roles.Should().NotContain("Glaze").And.Contain("Dough", "a new database starts with the seeded roles");
            (await dbContext.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty("it has every update of the application");
        }

        safety.Kind.Should().Be(BackupKind.BeforeStartOver);
        _backups.List().Should().ContainSingle(b => b.Path == safety.Path).Which.Kind.Should().Be(BackupKind.BeforeStartOver);
        (await SectionsAsync()).Should().BeEquivalentTo(["public", TinapayanRMSDbContext.Section], "the empty section took the application's place, and the one it replaced went");
        (await DatabaseExistsAsync(_database.Name + "_restoring")).Should().BeFalse("the empty copy took the database's place");
        (await DatabaseExistsAsync(_database.Name + DatabaseBackups.ReplacedSuffix)).Should().BeFalse("the one it replaced was dropped");

        // The safety backup is the data from just before: Breads comes back with it.
        await _backups.RestoreAsync(safety, Cancellation);
        (await CategoryNamesAsync()).Should().Equal("Breads");
    }

    [Test]
    public async Task A_restore_leaves_the_rest_of_the_database_and_its_connections_alone()
    {
        await ExecuteAsync("CREATE SCHEMA neighbour; CREATE TABLE neighbour.orders (id integer PRIMARY KEY); INSERT INTO neighbour.orders VALUES (1)");
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");
        await using var neighbour = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false, SearchPath = "neighbour" }.ConnectionString);
        await neighbour.OpenAsync(Cancellation);
        await using var order = new NpgsqlCommand("INSERT INTO orders VALUES (2); SELECT count(*) FROM orders", neighbour);
        (await order.ExecuteScalarAsync(Cancellation)).Should().Be(2L);

        await _backups.RestoreAsync(backup, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("Breads");
        order.CommandText = "INSERT INTO orders VALUES (3); SELECT count(*) FROM orders";
        (await order.ExecuteScalarAsync(Cancellation)).Should().Be(3L, "another application's connection carries on, its rows as they were");
        (await SectionsAsync()).Should().BeEquivalentTo(["neighbour", "public", TinapayanRMSDbContext.Section]);
    }

    [Test]
    public async Task A_restore_ends_what_holds_the_apps_tables_when_it_doesnt_finish()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");
        await using var stuck = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false }.ConnectionString);
        await stuck.OpenAsync(Cancellation);
        await using var save = new NpgsqlCommand("BEGIN; LOCK TABLE \"__EFMigrationsHistory\" IN ROW EXCLUSIVE MODE", stuck);
        await save.ExecuteNonQueryAsync(Cancellation);

        await _backups.RestoreAsync(backup, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("Breads");
        save.CommandText = "COMMIT";
        var commit = () => save.ExecuteNonQueryAsync(Cancellation);
        await commit.Should().ThrowAsync<NpgsqlException>("it was writing to the tables the restore replaced");
    }

    [Test]
    public async Task A_backup_from_before_the_app_had_a_section_restores_into_it()
    {
        await AddCategoryAsync("Breads");
        await _database.MoveOutOfItsSectionAsync(Cancellation);
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await DatabaseSections.TakeInAsync(_database.ConnectionString, Cancellation);
        await AddCategoryAsync("Cakes");

        (await _backups.ProveAsync(backup, Cancellation)).Updates.Should().BePositive();
        await _backups.RestoreAsync(backup, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("Breads");
        (await SectionsAsync()).Should().BeEquivalentTo(["public", TinapayanRMSDbContext.Section]);
    }

    [Test]
    public async Task What_a_restore_cut_short_brought_across_goes_at_the_next()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await ExecuteAsync($"CREATE SCHEMA {TinapayanRMSDbContext.Section}_restoring; CREATE TABLE {TinapayanRMSDbContext.Section}_restoring.half_done (id integer)");

        await _backups.RestoreAsync(backup, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("Breads");
        (await SectionsAsync()).Should().BeEquivalentTo(["public", TinapayanRMSDbContext.Section]);
    }

    [Test]
    public async Task A_restored_database_carries_on_numbering_where_the_backup_left_off()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await _backups.RestoreAsync(backup, Cancellation);

        var add = () => AddCategoryAsync("Cakes");

        await add.Should().NotThrowAsync("the identity sequences come back with the data, so a new row does not take a restored row's id");
        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
    }

    [Test]
    public async Task Two_backups_taken_straight_after_each_other_are_two_files_and_neither_overwrites_the_other()
    {
        await AddCategoryAsync("Breads");
        var first = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");

        var second = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        second.Path.Should().NotBe(first.Path, "names go to the second, and a name taken moves on a second");
        _backups.List().Select(b => b.Path).Should().Contain([first.Path, second.Path]);
        await _backups.RestoreAsync(first, Cancellation);
        (await CategoryNamesAsync()).Should().Equal(["Breads"], "the first backup still holds what it was taken with");
    }

    /// <summary>
    /// The database as a copy of the app before the "2026-11-09 innovation stage" upgrade left it, with a product still
    /// stored in Innovation's former stage, and the upgrade not recorded: as if the app had just gained it, its migration
    /// (InitialCreate) long applied.
    /// </summary>
    private async Task ForgetInnovationUpgradeAsync()
    {
        await using (var dbContext = _database.CreateDbContext())
        {
            dbContext.Products.Add(new Product { Name = "Ube Pandesal" });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        await ExecuteAsync("UPDATE products SET stage = 'ResearchAndDevelopment'");
        await ExecuteAsync("DELETE FROM data_upgrades WHERE id = '2026-11-09 innovation stage'");
    }

    /// <summary>The stages as stored, and whether the innovation upgrade is recorded.</summary>
    private async Task<(List<string> Stages, bool Recorded)> InnovationUpgradeAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        var stages = await dbContext.Database.SqlQuery<string>($"SELECT stage AS \"Value\" FROM products").ToListAsync(Cancellation);
        var recorded = await dbContext.DataUpgrades.AnyAsync(u => u.Id == "2026-11-09 innovation stage", Cancellation);
        return (stages, recorded);
    }

    // A backup from before the app gained a data upgrade whose migration it already had: its restore makes it.
    [Test]
    public async Task A_backup_missing_a_data_upgrade_added_after_its_migration_gets_it_as_it_is_restored()
    {
        await ForgetInnovationUpgradeAsync();
        var older = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        var restored = await _backups.RestoreAsync(older, Cancellation);

        restored.UpdatesApplied.Should().Be(1);
        (await InnovationUpgradeAsync()).Should().BeEquivalentTo((Stages: new List<string> { "Innovation" }, Recorded: true));
    }

    [Test]
    public async Task A_backup_from_an_earlier_version_is_brought_up_to_date()
    {
        string[] migrations;
        await using (var dbContext = _database.CreateDbContext())
        {
            migrations = [.. dbContext.Database.GetMigrations()];
        }

        Skip.When(migrations.Length < 2, "There is only one migration so far, so no earlier version of the database to back up.");
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.GetService<IMigrator>().MigrateAsync(migrations[^2], cancellationToken: Cancellation);
        }

        var older = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.Database.MigrateAsync(Cancellation);
        }

        var restored = await _backups.RestoreAsync(older, Cancellation);

        restored.UpdatesApplied.Should().Be(1);
        await using (var dbContext = _database.CreateDbContext())
        {
            (await dbContext.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
        }
    }

    [Test]
    public async Task A_backup_from_a_later_version_is_refused_and_nothing_changes()
    {
        await AddCategoryAsync("Breads");
        await ExecuteAsync("""INSERT INTO "__EFMigrationsHistory" (migration_id, product_version) VALUES ('99991231000000_FromTheFuture', '99.0.0')""");
        var later = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await ExecuteAsync("""DELETE FROM "__EFMigrationsHistory" WHERE migration_id = '99991231000000_FromTheFuture'""");
        await AddCategoryAsync("Cakes");

        var restore = () => _backups.RestoreAsync(later, Cancellation);

        await restore.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.LaterVersionText);
        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
        await using var dbContext = _database.CreateDbContext();
        (await dbContext.Database.GetAppliedMigrationsAsync(Cancellation)).Should().NotContain("99991231000000_FromTheFuture");
    }

    // Its migrations are all there, but not the record of an upgrade retired with its columns (DropLegacyColumns): its
    // seeding never finished, so its prices' packs may never have been filled in, and no copy of this version can now.
    [Test]
    public async Task A_backup_without_an_upgrade_this_version_retired_is_refused_and_nothing_changes()
    {
        await AddCategoryAsync("Breads");
        await ExecuteAsync("DELETE FROM data_upgrades WHERE id = '2026-12-03 brand price packs'");
        var unfinished = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await ExecuteAsync("INSERT INTO data_upgrades (id, applied_at) VALUES ('2026-12-03 brand price packs', now())");
        await AddCategoryAsync("Cakes");

        var restore = () => _backups.RestoreAsync(unfinished, Cancellation);

        await restore.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.TooOldText);
        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
    }

    [Test]
    public async Task The_daily_backup_is_taken_once_a_day()
    {
        var today = new DateTime(2026, 10, 3, 8, 0, 0);

        var first = await _backups.BackUpDailyIfDueAsync(today, Cancellation);
        var again = await _backups.BackUpDailyIfDueAsync(today.AddHours(5), Cancellation);
        var tomorrow = await _backups.BackUpDailyIfDueAsync(today.AddDays(1), Cancellation);

        first.Should().NotBeNull();
        first!.Kind.Should().Be(BackupKind.Automatic);
        again.Should().BeNull();
        tomorrow.Should().NotBeNull();
    }

    [Test]
    public async Task Only_the_newest_fourteen_automatic_backups_are_kept()
    {
        Directory.CreateDirectory(_folder);
        for (var day = 1; day <= 15; day++)
        {
            await File.WriteAllTextAsync(
                Path.Combine(_folder, BackupRules.FileNameFor(_database.Name, BackupKind.Automatic, new DateTime(2026, 9, day, 8, 0, 0))), "old", Cancellation);
        }

        var manual = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await _backups.BackUpDailyIfDueAsync(new DateTime(2026, 10, 3, 8, 0, 0), Cancellation);

        var automatic = _backups.List().Where(b => b.Kind == BackupKind.Automatic).ToList();
        automatic.Should().HaveCount(BackupRules.AutomaticBackupsKept);
        automatic.Min(b => b.TakenAt).Should().Be(new DateTime(2026, 9, 3, 8, 0, 0));
        File.Exists(manual.Path).Should().BeTrue("only automatic backups are ever deleted");
    }

    [Test]
    public async Task A_file_that_isnt_a_backup_is_refused_before_anything_changes()
    {
        await AddCategoryAsync("Breads");
        var notABackup = Path.Combine(Path.GetTempPath(), $"not a backup {Guid.NewGuid():N}.backup");
        await File.WriteAllTextAsync(notABackup, "Pandesal, 4.50", Cancellation);
        try
        {
            var copy = await _backups.CopyInAsync(notABackup, Cancellation);

            var inspect = () => _backups.InspectAsync(copy, Cancellation);
            var restore = () => _backups.RestoreAsync(copy, Cancellation);

            await inspect.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotADatabaseBackupText);
            await restore.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotADatabaseBackupText);
            (await CategoryNamesAsync()).Should().Equal("Breads");
            _backups.List().Should().NotContain(b => b.Kind == BackupKind.BeforeRestore, "it is refused before the safety backup is taken");
        }
        finally
        {
            File.Delete(notABackup);
        }
    }

    [Test]
    public async Task A_backup_is_proved_in_a_scratch_database_that_goes_after_and_the_data_is_untouched()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");

        var proof = await _backups.ProveAsync(backup, Cancellation);

        await using (var dbContext = _database.CreateDbContext())
        {
            proof.Updates.Should().Be(dbContext.Database.GetMigrations().Count(), "the restored copy records every update the backup's database had");
        }

        proof.Backup.Should().Be(backup);
        (await DatabaseExistsAsync($"{_database.Name}_{TinapayanRMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse("the scratch copy is dropped once it is counted");
        (await CategoryNamesAsync()).Should().Equal(["Breads", "Cakes"], "proving a backup never touches the database");
        _backups.List().Should().ContainSingle("a proof takes no safety backup: there is nothing to keep safe");
    }

    [Test]
    public async Task A_backup_from_before_sub_recipes_were_renamed_is_proved_with_its_sub_assemblies_counted()
    {
        await using (var dbContext = _database.CreateDbContext())
        {
            var migrations = dbContext.Database.GetMigrations().ToList();
            var rename = migrations.FindIndex(m => m.EndsWith("_RenameSubAssemblyToSubRecipe", StringComparison.Ordinal));
            await dbContext.GetService<IMigrator>().MigrateAsync(migrations[rename - 1], cancellationToken: Cancellation);
        }

        await ExecuteAsync("INSERT INTO sub_assembly_roles (name, sort_order, is_packaging, is_product_owned, can_go_into_other_sections) VALUES ('Old Glaze', 99, false, false, false)");
        await ExecuteAsync("INSERT INTO sub_assemblies (name, role_id) SELECT 'Old Chocolate Glaze', id FROM sub_assembly_roles WHERE name = 'Old Glaze'");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        var proof = await _backups.ProveAsync(backup, Cancellation);

        proof.Holds.Single(held => held.What == "sub-recipes").Count.Should().Be(1, "a backup is counted as it was taken, its sub-recipes still in sub_assemblies");
    }

    [Test]
    public async Task A_proof_drops_the_scratch_copies_an_earlier_version_left_and_keeps_to_names_postgresql_holds_whole()
    {
        // A database as long as one could be before the section came into a scratch copy's name, and the copies beside it.
        var name = $"{_database.Name}_{new string('x', 53)}"[..53];
        await using var database = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation, name);
        string[] left = [name + "_restoring", name + DatabaseBackups.ProvingSuffix, name + DatabaseBackups.ReplacedSuffix];
        foreach (var copy in left)
        {
            await ExecuteAsync($"CREATE DATABASE \"{copy}\"");
        }

        using var backups = new DatabaseBackups(database.CreateDbContextFactory(), _folder);
        await backups.ProveAsync(await backups.BackUpAsync(BackupKind.Manual, Cancellation), Cancellation);

        foreach (var copy in left)
        {
            (await DatabaseExistsAsync(copy)).Should().BeFalse($"{copy} was an earlier version's, and held all the data");
        }

        (await DatabaseExistsAsync(name[..(63 - "_rms_proving".Length)] + "_rms_proving")).Should().BeFalse("its own is dropped, under the name it was made with");
        (await DatabaseExistsAsync(name)).Should().BeTrue();
    }

    [Test]
    public async Task A_file_that_isnt_a_backup_fails_its_proof_and_leaves_no_scratch_database()
    {
        var notABackup = Path.Combine(Path.GetTempPath(), $"not a backup {Guid.NewGuid():N}.backup");
        await File.WriteAllTextAsync(notABackup, "Pandesal, 4.50", Cancellation);
        try
        {
            var prove = () => _backups.ProveAsync(new DatabaseBackup(notABackup, null, BackupKind.CopiedIn, DateTime.Now, 14), Cancellation);

            await prove.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotADatabaseBackupText);
            (await DatabaseExistsAsync($"{_database.Name}_{TinapayanRMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse();
        }
        finally
        {
            File.Delete(notABackup);
        }
    }

    [Test]
    public async Task A_backup_of_a_database_that_isnt_the_apps_fails_its_proof()
    {
        var other = _database.Name + "_other";
        await MaintenanceAsync($"CREATE DATABASE \"{other}\"");
        try
        {
            var otherConnection = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Database = other }.ConnectionString;
            using var otherBackups = new DatabaseBackups(new SharedTransactionDbContextFactory(otherConnection), _folder);
            var backup = await otherBackups.BackUpAsync(BackupKind.Manual, Cancellation);

            var prove = () => _backups.ProveAsync(backup, Cancellation);

            await prove.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.ProvedNotThisAppsText);
            (await DatabaseExistsAsync($"{_database.Name}_{TinapayanRMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse();
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await MaintenanceAsync($"DROP DATABASE IF EXISTS \"{other}\"");
        }
    }

    [Test]
    public async Task A_backup_copied_out_and_back_in_restores()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        var onTheStick = Path.Combine(Path.GetTempPath(), $"stick {Guid.NewGuid():N}.backup");
        try
        {
            await _backups.CopyToAsync(backup, onTheStick, Cancellation);
            await AddCategoryAsync("Cakes");

            var copy = await _backups.CopyInAsync(onTheStick, Cancellation);
            var header = await _backups.InspectAsync(copy, Cancellation);
            await _backups.RestoreAsync(copy, Cancellation);

            copy.Kind.Should().Be(BackupKind.CopiedIn);
            header.DatabaseName.Should().Be(_database.Name);
            (await CategoryNamesAsync()).Should().Equal("Breads");
        }
        finally
        {
            File.Delete(onTheStick);
        }
    }

    [Test]
    public async Task A_backup_of_another_database_restores_over_this_one()
    {
        await AddCategoryAsync("Breads");
        await using var other = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation);
        await using (var dbContext = other.CreateDbContext())
        {
            dbContext.RawMaterialCategories.Add(new RawMaterialCategory { Name = "From the other computer", Type = RawMaterialCategoryType.Ingredient });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        using var otherBackups = new DatabaseBackups(other.CreateDbContextFactory(), _folder);
        var fromElsewhere = await otherBackups.BackUpAsync(BackupKind.Manual, Cancellation);

        await _backups.RestoreAsync(fromElsewhere, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("From the other computer");
    }

    [Test]
    public async Task Copying_a_backup_onto_itself_leaves_it_whole()
    {
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        await _backups.CopyToAsync(backup, backup.Path, Cancellation);

        new FileInfo(backup.Path).Length.Should().Be(backup.SizeBytes);
    }

    // The app ended as a restore put its restored copy in place, between renaming the database aside and renaming the
    // copy into its place: nothing has the database's name, and every screen would fail to load.
    [Test]
    public async Task A_restore_cut_short_between_its_renames_is_put_back_at_the_next_start()
    {
        await AddCategoryAsync("Breads");
        var replaced = _database.Name + DatabaseBackups.ReplacedSuffix;
        try
        {
            NpgsqlConnection.ClearAllPools();
            await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" WITH ALLOW_CONNECTIONS false");
            await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" RENAME TO \"{replaced}\"");

            (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeTrue();

            (await CategoryNamesAsync()).Should().Equal("Breads");
        }
        finally
        {
            await MaintenanceAsync($"DROP DATABASE IF EXISTS \"{replaced}\"");
        }
    }

    // A restore that swapped its copy in but was cut short before it dropped the one it replaced: the database is there,
    // and nothing of the one set aside is the app's to touch (the next restore drops it first).
    [Test]
    public async Task Nothing_is_put_back_while_the_database_is_there()
    {
        await AddCategoryAsync("Breads");
        var replaced = _database.Name + DatabaseBackups.ReplacedSuffix;
        try
        {
            await MaintenanceAsync($"CREATE DATABASE \"{replaced}\" TEMPLATE template0");

            (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeFalse();

            (await CategoryNamesAsync()).Should().Equal("Breads");
        }
        finally
        {
            await MaintenanceAsync($"DROP DATABASE IF EXISTS \"{replaced}\"");
        }

        (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeFalse("with none set aside there is nothing to put back");
    }

    // The app ended as a restore waited for everyone to leave the database it had closed, before it renamed it aside: the
    // database is there, but nothing can open it.
    [Test]
    public async Task A_restore_cut_short_after_it_closed_the_database_is_opened_again_at_the_next_start()
    {
        await AddCategoryAsync("Breads");
        NpgsqlConnection.ClearAllPools();
        await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" WITH ALLOW_CONNECTIONS false");

        (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeTrue();

        (await CategoryNamesAsync()).Should().Equal("Breads");
        (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeFalse("an open database has nothing to put back");
    }

    // Another copy of the app (another Windows user's) is swapping a restored copy in, and closed the database on purpose:
    // opening it again would let connections in that keep the swap from renaming it.
    [Test]
    public async Task A_database_closed_by_a_swap_under_way_is_left_closed()
    {
        var settings = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres", Pooling = false };
        await using var swapping = new NpgsqlConnection(settings.ConnectionString);
        await swapping.OpenAsync(Cancellation);
        await using (var take = new NpgsqlCommand("SELECT pg_advisory_lock(@key, hashtext(@name))", swapping))
        {
            take.Parameters.AddWithValue("key", DatabaseBackups.App.SwapLockKey);
            take.Parameters.AddWithValue("name", _database.Name);
            await take.ExecuteNonQueryAsync(Cancellation);
        }

        NpgsqlConnection.ClearAllPools();
        await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" WITH ALLOW_CONNECTIONS false");
        var recovering = _backups.RecoverInterruptedRestoreAsync(Cancellation);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), Cancellation);

            recovering.IsCompleted.Should().BeFalse("told there is nothing to put back, the application would make an empty database between the swap's renames");
            (await AllowsConnectionsAsync()).Should().BeFalse();
        }
        finally
        {
            await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" WITH ALLOW_CONNECTIONS true");
            await swapping.CloseAsync();
        }

        (await recovering).Should().BeFalse("it was opened again, as a swap ends");
    }

    [Test]
    public async Task A_restore_still_goes_through_with_its_swap_lock()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");

        await _backups.RestoreAsync(backup, Cancellation);

        (await CategoryNamesAsync()).Should().Equal("Breads");
        (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeFalse("the lock went with the swap's connection");
    }

    [Test]
    public async Task A_backup_the_app_took_is_proved()
    {
        using var backups = RecordingTaken(out _);
        var backup = await backups.BackUpAsync(BackupKind.Automatic, Cancellation);

        (await backups.NewestTakenAsync(Cancellation)).Should().Be(backup);
        (await backups.ProveAsync(backup, Cancellation)).Backup.Should().Be(backup);
    }

    // Every Windows user can write to the backups folder, and restoring a file runs whatever SQL it holds: a file named as
    // the newest backup, put there by hand, would be restored by the weekly proof with nobody asking.
    [Test]
    public async Task A_file_put_in_the_folder_by_hand_is_neither_the_newest_taken_nor_proved()
    {
        using var backups = RecordingTaken(out _);
        var taken = await backups.BackUpAsync(BackupKind.Automatic, Cancellation);
        var planted = Path.Combine(_folder, BackupRules.FileNameFor(_database.Name, BackupKind.Manual, DateTime.Now.AddMinutes(5)));
        File.Copy(taken.Path, planted);
        var plantedBackup = backups.List().Single(b => b.Path == planted);

        (await backups.NewestAsync(Cancellation))!.Path.Should().Be(planted, "it is the newest in the folder all the same");
        (await backups.NewestTakenAsync(Cancellation)).Should().Be(taken);
        var prove = () => backups.ProveAsync(plantedBackup, Cancellation);
        await prove.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotAsTakenText);
    }

    [Test]
    public async Task A_backup_changed_since_the_app_took_it_isnt_proved()
    {
        using var backups = RecordingTaken(out _);
        var backup = await backups.BackUpAsync(BackupKind.Automatic, Cancellation);
        await using (var file = new FileStream(backup.Path, FileMode.Append))
        {
            file.WriteByte(0);
        }

        var prove = () => backups.ProveAsync(backup, Cancellation);

        await prove.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotAsTakenText);
        (await DatabaseExistsAsync($"{_database.Name}_{TinapayanRMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse("it is refused before anything is restored");
    }

    [Test]
    public async Task The_record_of_backups_taken_lets_go_of_one_deleted()
    {
        using var backups = RecordingTaken(out var record);
        var first = await backups.BackUpAsync(BackupKind.Manual, Cancellation);
        File.Delete(first.Path);

        await backups.BackUpAsync(BackupKind.Manual, Cancellation);

        record.ReadList("backups-taken").Should().ContainSingle();
    }

    /// <summary>Backups that record each one taken, in a view state of their own (<paramref name="record"/>), as the app's do.</summary>
    private DatabaseBackups RecordingTaken(out InMemoryViewState record)
    {
        record = new InMemoryViewState();
        return new DatabaseBackups(_database.CreateDbContextFactory(), _folder, takenRecord: record);
    }

    private async Task<bool> AllowsConnectionsAsync()
    {
        var settings = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand("SELECT datallowconn FROM pg_database WHERE datname = @name", connection);
        command.Parameters.AddWithValue("name", _database.Name);
        return (bool)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    private sealed class InMemoryViewState : IViewStateStore
    {
        private readonly Dictionary<string, IReadOnlyList<string>> _values = [];

        public IReadOnlyList<string>? ReadList(string key) => _values.GetValueOrDefault(key);

        public void WriteList(string key, IReadOnlyList<string> values) => _values[key] = [.. values];
    }

    /// <summary>
    /// Waits until a backup's pg_dump is held up by a lock on this test's database, its turn taken, or until
    /// <paramref name="backUp"/> has ended without that.
    /// </summary>
    private async Task UntilABackupWaitsForALockAsync(Task backUp)
    {
        var settings = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock')", connection);
        command.Parameters.AddWithValue("database", _database.Name);
        while (!backUp.IsCompleted && !(bool)(await command.ExecuteScalarAsync(Cancellation))!)
        {
            await Task.Delay(25, Cancellation);
        }
    }

    [Test]
    public async Task The_apps_databases_are_listed_but_not_another_apps_nor_a_scratch_one()
    {
        var other = _database.Name + "_other";
        await MaintenanceAsync($"CREATE DATABASE \"{other}\"");
        await using var scratch = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation, _database.Name + DatabaseBackups.ProvingSuffix);
        try
        {
            var listed = await _backups.ListAppDatabasesAsync(Cancellation);

            listed.Should().Contain(_database.Name)
                .And.NotContain(other, "it records none of the application's updates")
                .And.NotContain(scratch.Name, "a proof's scratch database is the backups' own");
            var sized = await _backups.SizeAsync([_database.Name, other + "_dropped"], Cancellation);
            sized.Should().ContainSingle("one not on the server has no size").Which.Name.Should().Be(_database.Name);
            sized[0].SizeBytes.Should().BeGreaterThan(0);
        }
        finally
        {
            await MaintenanceAsync($"DROP DATABASE IF EXISTS \"{other}\"");
        }
    }

    /// <summary>
    /// As another app's database whose tables another role owns, as on the developer's server: asked whether it
    /// may read the record first, the list passes it over without an error in the server's log.
    /// </summary>
    [Test]
    public async Task A_database_whose_record_of_updates_this_account_may_not_read_isnt_listed()
    {
        var locked = _database.Name + "_locked";
        await MaintenanceAsync($"CREATE DATABASE \"{locked}\"");
        try
        {
            string migration;
            await using (var dbContext = _database.CreateDbContext())
            {
                migration = dbContext.Database.GetMigrations().First();
            }

            var settings = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Database = locked, SearchPath = DatabaseSections.Earlier, Pooling = false };
            await using (var connection = new NpgsqlConnection(settings.ConnectionString))
            {
                await connection.OpenAsync(Cancellation);
                await using var command = new NpgsqlCommand(
                    $"""
                    CREATE TABLE "__EFMigrationsHistory" (migration_id varchar(150) PRIMARY KEY, product_version varchar(32) NOT NULL);
                    INSERT INTO "__EFMigrationsHistory" VALUES ('{migration}', '11.0.0');
                    REVOKE SELECT ON "__EFMigrationsHistory" FROM CURRENT_USER;
                    """,
                    connection);
                await command.ExecuteNonQueryAsync(Cancellation);
            }

            (await _backups.ListAppDatabasesAsync(Cancellation)).Should().Contain(_database.Name)
                .And.NotContain(locked, "its record of updates is the application's, but this account may not read it");
        }
        finally
        {
            await MaintenanceAsync($"DROP DATABASE IF EXISTS \"{locked}\"");
        }
    }

    /// <summary>
    /// As a database being dropped as the list reads it: a drop ends this account's connections to it first
    /// (pg_terminate_backend, as DropDatabaseAsync and the tests' ThrowawayDatabase do), which the list's connection gets as
    /// 57P01, or, when the end comes while Npgsql is still writing the query, as a broken stream (as on CI, 2026-12-05).
    /// Here its record of updates is a view that ends the connection reading it, so the list meets that every time.
    /// </summary>
    [Test]
    public async Task A_database_whose_connection_is_ended_as_the_list_reads_it_isnt_listed_and_the_rest_are()
    {
        var ending = _database.Name + "_ending";
        await MaintenanceAsync($"CREATE DATABASE \"{ending}\"");
        try
        {
            var settings = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Database = ending, SearchPath = DatabaseSections.Earlier, Pooling = false };
            await using (var connection = new NpgsqlConnection(settings.ConnectionString))
            {
                await connection.OpenAsync(Cancellation);
                await using var command = new NpgsqlCommand(
                    """
                    CREATE FUNCTION end_this_connection() RETURNS TABLE (migration_id varchar(150)) LANGUAGE plpgsql AS $$
                    BEGIN
                        PERFORM pg_terminate_backend(pg_backend_pid());
                        PERFORM pg_sleep(5);
                    END
                    $$;
                    CREATE VIEW "__EFMigrationsHistory" AS SELECT migration_id FROM end_this_connection();
                    """,
                    connection);
                await command.ExecuteNonQueryAsync(Cancellation);
            }

            (await _backups.ListAppDatabasesAsync(Cancellation)).Should().Contain(_database.Name, "the others are still listed")
                .And.NotContain(ending, "its connection was ended as it was read, as a drop ends it");
        }
        finally
        {
            await MaintenanceAsync($"DROP DATABASE IF EXISTS \"{ending}\"");
        }
    }

    [Test]
    public async Task A_new_empty_database_has_every_update_and_nothing_else_and_its_name_cant_be_taken_twice()
    {
        await using var made = ThrowawayDatabase.Of(fixture.ConnectionString, _database.Name + "_new");

        await _backups.CreateEmptyAsync(made.Name, Cancellation);

        await using (var dbContext = made.CreateDbContext())
        {
            (await dbContext.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
            (await dbContext.RawMaterialCategories.CountAsync(Cancellation)).Should().Be(0);
        }

        (await _backups.ListAppDatabasesAsync(Cancellation)).Should().Contain(made.Name);
        var again = () => _backups.CreateEmptyAsync(made.Name, Cancellation);
        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage($"There is a database named {made.Name} already*");
    }

    [Test]
    public async Task A_new_database_from_a_backup_holds_its_data_and_the_open_one_is_untouched()
    {
        await AddCategoryAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddCategoryAsync("Cakes");
        await using var made = ThrowawayDatabase.Of(fixture.ConnectionString, _database.Name + "_copy");

        await _backups.CreateFromBackupAsync(backup, made.Name, Cancellation);

        await using (var dbContext = made.CreateDbContext())
        {
            (await dbContext.RawMaterialCategories.Select(c => c.Name).ToListAsync(Cancellation)).Should().Equal("Breads");
        }

        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
        (await DatabaseExistsAsync(made.Name + "_rms_restoring")).Should().BeFalse();
        _backups.List().Should().ContainSingle("no safety backup is taken: the open database is not touched");
    }

    [Test]
    public async Task A_new_database_from_a_later_versions_backup_or_under_a_taken_name_is_refused_and_leaves_nothing()
    {
        await ExecuteAsync("""INSERT INTO "__EFMigrationsHistory" (migration_id, product_version) VALUES ('99991231000000_FromTheFuture', '99.0.0')""");
        var later = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        var name = _database.Name + "_later";

        var fromLater = () => _backups.CreateFromBackupAsync(later, name, Cancellation);
        var overOpen = () => _backups.CreateFromBackupAsync(later, _database.Name, Cancellation);

        await fromLater.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.LaterVersionText);
        (await DatabaseExistsAsync(name)).Should().BeFalse();
        (await DatabaseExistsAsync(name + "_rms_restoring")).Should().BeFalse();
        await overOpen.Should().ThrowAsync<BusinessRuleException>().WithMessage($"There is a database named {_database.Name} already*");
    }

    // Windows gives the folder's permissions to a file already in it only when this user may change the file's own, so one
    // another Windows user wrote keeps its own entries. One with entries set apart from the folder's stands in for it here.
    [Test]
    [SupportedOSPlatform("windows")]
    public async Task A_backup_still_open_to_every_windows_user_is_closed_with_the_folder()
    {
        Directory.CreateDirectory(_folder);
        var earlier = new FileInfo(Path.Combine(_folder, BackupRules.FileNameFor(_database.Name, BackupKind.Manual, DateTime.Now.AddDays(-1))));
        await File.WriteAllTextAsync(earlier.FullName, "an earlier backup", Cancellation);
        var written = new DateTime(2026, 11, 2, 8, 30, 0, DateTimeKind.Utc);
        earlier.LastWriteTimeUtc = written;
        var open = new FileSecurity();
        open.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        open.AddAccessRule(new FileSystemAccessRule(CurrentUser, FileSystemRights.FullControl, AccessControlType.Allow));
        open.AddAccessRule(new FileSystemAccessRule(Sid(WellKnownSidType.BuiltinUsersSid), FileSystemRights.Modify, AccessControlType.Allow));
        earlier.SetAccessControl(open);

        _backups.EnsureFolder();

        earlier.Refresh();
        Accounts(Rules(earlier.GetAccessControl())).Should().NotContain(Sid(WellKnownSidType.BuiltinUsersSid));
        (await File.ReadAllTextAsync(earlier.FullName, Cancellation)).Should().Be("an earlier backup");
        earlier.LastWriteTimeUtc.Should().Be(written);
        Directory.GetFiles(_folder).Should().ContainSingle("nothing else is left beside it");
    }

    [Test]
    [SupportedOSPlatform("windows")]
    public async Task A_folder_closed_to_this_windows_user_says_so()
    {
        _backups.EnsureFolder();
        var directory = new DirectoryInfo(_folder);
        var noListing = new FileSystemAccessRule(CurrentUser, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = directory.GetAccessControl();
        security.AddAccessRule(noListing);
        directory.SetAccessControl(security);
        try
        {
            var newest = () => _backups.NewestAsync(Cancellation);

            await newest.Should().ThrowAsync<BusinessRuleException>().WithMessage("*belongs to another Windows user*");
        }
        finally
        {
            security.RemoveAccessRule(noListing);
            directory.SetAccessControl(security);
        }
    }

    [Test]
    public async Task A_backup_that_cant_be_recorded_is_still_taken()
    {
        using var backups = new DatabaseBackups(_database.CreateDbContextFactory(), _folder, takenRecord: new UnreadableBackups());

        var backup = await backups.BackUpAsync(BackupKind.Automatic, Cancellation);

        File.Exists(backup.Path).Should().BeTrue();
        (await backups.NewestTakenAsync(Cancellation)).Should().BeNull("only one recorded is proved");
    }

    /// <summary>Fails as hashing a backup another program holds open does, on the record's way to being written.</summary>
    private sealed class UnreadableBackups : IViewStateStore
    {
        public IReadOnlyList<string>? ReadList(string key) => null;

        public void WriteList(string key, IReadOnlyList<string> values) => throw new IOException("The process cannot access the file.");
    }

    // A proof cut short can't delete its copy, which holds the whole database; one another copy of the app is proving stays.
    [Test]
    public async Task A_proof_deletes_the_copies_an_earlier_one_left_behind()
    {
        using var backups = RecordingTaken(out _);
        var backup = await backups.BackUpAsync(BackupKind.Automatic, Cancellation);
        string CopyMade(DateTime at)
        {
            var path = Path.Combine(Path.GetTempPath(), $"{DatabaseBackups.App.ProofCopyPrefix}{Guid.NewGuid():N}{BackupRules.Extension}");
            File.WriteAllText(path, "a copy");
            File.SetCreationTimeUtc(path, at);
            return path;
        }

        var leftBehind = CopyMade(DateTime.UtcNow.AddDays(-2));
        var inUse = CopyMade(DateTime.UtcNow);
        try
        {
            await backups.ProveAsync(backup, Cancellation);

            File.Exists(leftBehind).Should().BeFalse();
            File.Exists(inUse).Should().BeTrue();
        }
        finally
        {
            File.Delete(leftBehind);
            File.Delete(inUse);
        }
    }

    [Test]
    public async Task The_statistics_of_the_apps_tables_are_brought_up_to_date()
    {
        await AddCategoryAsync("Breads");
        await AddCategoryAsync("Cakes");
        await AddCategoryAsync("Pastries");
        (await PlannerRowsAsync("raw_material_categories")).Should().Be(-1, "nothing has analyzed the new database's tables yet");

        await _backups.AnalyzeAsync(Cancellation);

        (await PlannerRowsAsync("raw_material_categories")).Should().Be(3);
        (await PlannerRowsAsync("__EFMigrationsHistory")).Should().BePositive("every table of the application's is analyzed");
    }

    /// <summary>A migration holding a table, say: waiting for it could hold the backups' turn for as long as it runs.</summary>
    [Test]
    public async Task A_table_another_statement_has_locked_is_passed_over_rather_than_waited_for()
    {
        await AddCategoryAsync("Breads");
        await using var holder = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false }.ConnectionString);
        await holder.OpenAsync(Cancellation);
        await using (var transaction = await holder.BeginTransactionAsync(Cancellation))
        {
            await using (var lockTable = new NpgsqlCommand("LOCK TABLE units_of_measure IN ACCESS EXCLUSIVE MODE", holder, transaction))
            {
                await lockTable.ExecuteNonQueryAsync(Cancellation);
            }

            await _backups.AnalyzeAsync(Cancellation).WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

            await transaction.RollbackAsync(Cancellation);
        }

        (await PlannerRowsAsync("raw_material_categories")).Should().Be(1);
        (await PlannerRowsAsync("units_of_measure")).Should().Be(-1, "it was passed over");
    }

    /// <summary>How many rows PostgreSQL's planner takes <paramref name="table"/> to hold, as its last ANALYZE found: -1 before any.</summary>
    private async Task<float> PlannerRowsAsync(string table)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand("SELECT reltuples FROM pg_class WHERE oid = to_regclass(format('%I', @table::text))", connection);
        command.Parameters.AddWithValue("table", table);
        return (float)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    /// <summary>A statement on the server's maintenance database, unpooled, as the app's own run there.</summary>
    private async Task MaintenanceAsync(string sql)
    {
        var settings = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres", Pooling = false, CommandTimeout = 600 };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    /// <summary>The database's schemas, but PostgreSQL's own.</summary>
    private async Task<List<string>> SectionsAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        return await dbContext.Database
            .SqlQuery<string>($"SELECT nspname::text AS \"Value\" FROM pg_namespace WHERE nspname NOT LIKE 'pg\\_%' AND nspname <> 'information_schema' ORDER BY 1")
            .ToListAsync(Cancellation);
    }

    private async Task<bool> DatabaseExistsAsync(string name)
    {
        var settings = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT FROM pg_database WHERE datname = @name)", connection);
        command.Parameters.AddWithValue("name", name);
        return (bool)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    private async Task AddCategoryAsync(string name)
    {
        await using var dbContext = _database.CreateDbContext();
        dbContext.RawMaterialCategories.Add(new RawMaterialCategory { Name = name, Type = RawMaterialCategoryType.Ingredient });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<List<string>> CategoryNamesAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        return await dbContext.RawMaterialCategories.OrderBy(c => c.Name).Select(c => c.Name).ToListAsync(Cancellation);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var dbContext = _database.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync(sql, Cancellation);
    }
}
