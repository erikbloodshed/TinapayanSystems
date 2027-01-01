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
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Services;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Services;

/// <summary>
/// Real backups and restores by pg_dump and pg_restore, of a database of each test's own (ThrowawayDatabase) into a
/// folder of its own under ProgramData, set up as the app's is. In the database collection, so they run one at a time with the other database tests: a restore
/// clears every pooled connection.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public sealed class DatabaseBackupsTests(DatabaseFixture fixture) : IAsyncDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanBMS", "Test Backups", Guid.NewGuid().ToString("N"));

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

    // Until 2026-12-12 the app gave every Windows user Modify on the folder: its owner's next backup takes that away, from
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
        using var backups = new DatabaseBackups(new TestDbContextFactory(noPassword.ConnectionString), _folder, toolTimeout: TimeSpan.FromSeconds(30));

        var backUp = () => backups.BackUpAsync(BackupKind.Manual, Cancellation);

        (await backUp.Should().ThrowAsync<PostgresToolException>()).Which.Error.Should().Contain("no password supplied");
        Directory.GetFiles(_folder).Should().BeEmpty("nothing of it is left behind");
    }

    /// <summary>pg_dump waits for as long as a table it needs is held, and nothing else ends that wait. What it left isn't a backup, and it holds no one up.</summary>
    [Test]
    public async Task A_tool_that_hangs_is_stopped_and_lets_the_next_backup_through()
    {
        var today = new DateTime(2026, 10, 3, 8, 0, 0);
        using var backups = new DatabaseBackups(_database.CreateDbContextFactory(), _folder, toolTimeout: TimeSpan.FromSeconds(3));
        await using (var holder = _database.CreateDbContext())
        {
            await using var holding = await holder.Database.BeginTransactionAsync(Cancellation);
            await holder.Database.ExecuteSqlRawAsync("LOCK TABLE saved_plans IN ACCESS EXCLUSIVE MODE", Cancellation);

            var backUp = () => backups.BackUpDailyIfDueAsync(today, Cancellation);

            await backUp.Should().ThrowAsync<TimeoutException>();
            backups.List().Should().BeEmpty("what it wrote before it was stopped is not a backup");
        }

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
                await holder.Database.ExecuteSqlRawAsync("LOCK TABLE saved_plans IN ACCESS EXCLUSIVE MODE", Cancellation);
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
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddPlanAsync("Cakes");

        var restored = await _backups.RestoreAsync(backup, Cancellation);

        (await PlanNamesAsync()).Should().Equal("Breads");
        restored.UpdatesApplied.Should().Be(0);
        restored.SafetyBackup.Kind.Should().Be(BackupKind.BeforeRestore);
        File.Exists(restored.SafetyBackup.Path).Should().BeTrue();

        // The safety backup is the data from just before: Cakes comes back with it.
        await _backups.RestoreAsync(restored.SafetyBackup, Cancellation);
        (await PlanNamesAsync()).Should().Equal("Breads", "Cakes");
    }

    [Test]
    public async Task A_restore_leaves_the_rest_of_the_database_and_its_connections_alone()
    {
        await ExecuteAsync("CREATE SCHEMA neighbour; CREATE TABLE neighbour.orders (id integer PRIMARY KEY); INSERT INTO neighbour.orders VALUES (1)");
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddPlanAsync("Cakes");
        await using var neighbour = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false, SearchPath = "neighbour" }.ConnectionString);
        await neighbour.OpenAsync(Cancellation);
        await using var order = new NpgsqlCommand("INSERT INTO orders VALUES (2); SELECT count(*) FROM orders", neighbour);
        (await order.ExecuteScalarAsync(Cancellation)).Should().Be(2L);

        await _backups.RestoreAsync(backup, Cancellation);

        (await PlanNamesAsync()).Should().Equal("Breads");
        order.CommandText = "INSERT INTO orders VALUES (3); SELECT count(*) FROM orders";
        (await order.ExecuteScalarAsync(Cancellation)).Should().Be(3L, "another application's connection carries on, its rows as they were");
        (await SectionsAsync()).Should().BeEquivalentTo(["neighbour", "public", TinapayanBMSDbContext.Section]);
    }

    [Test]
    public async Task A_restore_ends_what_holds_the_apps_tables_when_it_doesnt_finish()
    {
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddPlanAsync("Cakes");
        await using var stuck = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = false }.ConnectionString);
        await stuck.OpenAsync(Cancellation);
        await using var save = new NpgsqlCommand("BEGIN; LOCK TABLE \"__EFMigrationsHistory\" IN ROW EXCLUSIVE MODE", stuck);
        await save.ExecuteNonQueryAsync(Cancellation);

        await _backups.RestoreAsync(backup, Cancellation);

        (await PlanNamesAsync()).Should().Equal("Breads");
        save.CommandText = "COMMIT";
        var commit = () => save.ExecuteNonQueryAsync(Cancellation);
        await commit.Should().ThrowAsync<NpgsqlException>("it was writing to the tables the restore replaced");
    }

    [Test]
    public async Task A_backup_from_before_the_app_had_a_section_restores_into_it()
    {
        await AddPlanAsync("Breads");
        await _database.MoveOutOfItsSectionAsync(Cancellation);
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await DatabaseSections.TakeInAsync(_database.ConnectionString, Cancellation);
        await AddPlanAsync("Cakes");

        (await _backups.ProveAsync(backup, Cancellation)).Updates.Should().BePositive();
        await _backups.RestoreAsync(backup, Cancellation);

        (await PlanNamesAsync()).Should().Equal("Breads");
        (await SectionsAsync()).Should().BeEquivalentTo(["public", TinapayanBMSDbContext.Section]);
    }

    [Test]
    public async Task What_a_restore_cut_short_brought_across_goes_at_the_next()
    {
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await ExecuteAsync($"CREATE SCHEMA {TinapayanBMSDbContext.Section}_restoring; CREATE TABLE {TinapayanBMSDbContext.Section}_restoring.half_done (id integer)");

        await _backups.RestoreAsync(backup, Cancellation);

        (await PlanNamesAsync()).Should().Equal("Breads");
        (await SectionsAsync()).Should().BeEquivalentTo(["public", TinapayanBMSDbContext.Section]);
    }

    [Test]
    public async Task A_restored_database_carries_on_numbering_where_the_backup_left_off()
    {
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await _backups.RestoreAsync(backup, Cancellation);

        var add = () => AddPlanAsync("Cakes");

        await add.Should().NotThrowAsync("the identity sequences come back with the data, so a new row does not take a restored row's id");
        (await PlanNamesAsync()).Should().Equal("Breads", "Cakes");
    }

    [Test]
    public async Task Two_backups_taken_straight_after_each_other_are_two_files_and_neither_overwrites_the_other()
    {
        await AddPlanAsync("Breads");
        var first = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddPlanAsync("Cakes");

        var second = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);

        second.Path.Should().NotBe(first.Path, "names go to the second, and a name taken moves on a second");
        _backups.List().Select(b => b.Path).Should().Contain([first.Path, second.Path]);
        await _backups.RestoreAsync(first, Cancellation);
        (await PlanNamesAsync()).Should().Equal(["Breads"], "the first backup still holds what it was taken with");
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
        await AddPlanAsync("Breads");
        await ExecuteAsync("""INSERT INTO "__EFMigrationsHistory" (migration_id, product_version) VALUES ('99991231000000_FromTheFuture', '99.0.0')""");
        var later = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await ExecuteAsync("""DELETE FROM "__EFMigrationsHistory" WHERE migration_id = '99991231000000_FromTheFuture'""");
        await AddPlanAsync("Cakes");

        var restore = () => _backups.RestoreAsync(later, Cancellation);

        await restore.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.LaterVersionText);
        (await PlanNamesAsync()).Should().Equal("Breads", "Cakes");
        await using var dbContext = _database.CreateDbContext();
        (await dbContext.Database.GetAppliedMigrationsAsync(Cancellation)).Should().NotContain("99991231000000_FromTheFuture");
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
        await AddPlanAsync("Breads");
        var notABackup = Path.Combine(Path.GetTempPath(), $"not a backup {Guid.NewGuid():N}.backup");
        await File.WriteAllTextAsync(notABackup, "Pandesal, 4.50", Cancellation);
        try
        {
            var copy = await _backups.CopyInAsync(notABackup, Cancellation);

            var inspect = () => _backups.InspectAsync(copy, Cancellation);
            var restore = () => _backups.RestoreAsync(copy, Cancellation);

            await inspect.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotADatabaseBackupText);
            await restore.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupRules.NotADatabaseBackupText);
            (await PlanNamesAsync()).Should().Equal("Breads");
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
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddPlanAsync("Cakes");

        var proof = await _backups.ProveAsync(backup, Cancellation);

        await using (var dbContext = _database.CreateDbContext())
        {
            proof.Updates.Should().Be(dbContext.Database.GetMigrations().Count(), "the restored copy records every update the backup's database had");
        }

        proof.Backup.Should().Be(backup);
        (await DatabaseExistsAsync($"{_database.Name}_{TinapayanBMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse("the scratch copy is dropped once it is counted");
        (await PlanNamesAsync()).Should().Equal(["Breads", "Cakes"], "proving a backup never touches the database");
        _backups.List().Should().ContainSingle("a proof takes no safety backup: there is nothing to keep safe");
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
            (await DatabaseExistsAsync($"{_database.Name}_{TinapayanBMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse();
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
            using var otherBackups = new DatabaseBackups(new TestDbContextFactory(otherConnection), _folder);
            var backup = await otherBackups.BackUpAsync(BackupKind.Manual, Cancellation);

            var prove = () => _backups.ProveAsync(backup, Cancellation);

            await prove.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.ProvedNotThisAppsText);
            (await DatabaseExistsAsync($"{_database.Name}_{TinapayanBMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse();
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
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        var onTheStick = Path.Combine(Path.GetTempPath(), $"stick {Guid.NewGuid():N}.backup");
        try
        {
            await _backups.CopyToAsync(backup, onTheStick, Cancellation);
            await AddPlanAsync("Cakes");

            var copy = await _backups.CopyInAsync(onTheStick, Cancellation);
            var header = await _backups.InspectAsync(copy, Cancellation);
            await _backups.RestoreAsync(copy, Cancellation);

            copy.Kind.Should().Be(BackupKind.CopiedIn);
            header.DatabaseName.Should().Be(_database.Name);
            (await PlanNamesAsync()).Should().Equal("Breads");
        }
        finally
        {
            File.Delete(onTheStick);
        }
    }

    [Test]
    public async Task A_backup_of_another_database_restores_over_this_one()
    {
        await AddPlanAsync("Breads");
        await using var other = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation);
        await using (var dbContext = other.CreateDbContext())
        {
            dbContext.SavedPlans.Add(new SavedPlan { Name = "From the other computer", SavedAt = new DateTime(2026, 11, 28, 7, 0, 0) });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        using var otherBackups = new DatabaseBackups(other.CreateDbContextFactory(), _folder);
        var fromElsewhere = await otherBackups.BackUpAsync(BackupKind.Manual, Cancellation);

        await _backups.RestoreAsync(fromElsewhere, Cancellation);

        (await PlanNamesAsync()).Should().Equal("From the other computer");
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
        await AddPlanAsync("Breads");
        var replaced = _database.Name + DatabaseBackups.ReplacedSuffix;
        try
        {
            NpgsqlConnection.ClearAllPools();
            await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" WITH ALLOW_CONNECTIONS false");
            await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" RENAME TO \"{replaced}\"");

            (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeTrue();

            (await PlanNamesAsync()).Should().Equal("Breads");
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
        await AddPlanAsync("Breads");
        var replaced = _database.Name + DatabaseBackups.ReplacedSuffix;
        try
        {
            await MaintenanceAsync($"CREATE DATABASE \"{replaced}\" TEMPLATE template0");

            (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeFalse();

            (await PlanNamesAsync()).Should().Equal("Breads");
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
        await AddPlanAsync("Breads");
        NpgsqlConnection.ClearAllPools();
        await MaintenanceAsync($"ALTER DATABASE \"{_database.Name}\" WITH ALLOW_CONNECTIONS false");

        (await _backups.RecoverInterruptedRestoreAsync(Cancellation)).Should().BeTrue();

        (await PlanNamesAsync()).Should().Equal("Breads");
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
        await AddPlanAsync("Breads");
        var backup = await _backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await AddPlanAsync("Cakes");

        await _backups.RestoreAsync(backup, Cancellation);

        (await PlanNamesAsync()).Should().Equal("Breads");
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

    // Every Windows user could write to the backups folder, an administrator still can, and restoring a file runs whatever
    // SQL it holds: a file named as the newest backup, put there by hand, would be restored by the weekly proof with
    // nobody asking.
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
        (await DatabaseExistsAsync($"{_database.Name}_{TinapayanBMSDbContext.Section}{DatabaseBackups.ProvingSuffix}")).Should().BeFalse("it is refused before anything is restored");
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

    /// <summary>A saved plan named <paramref name="name"/>: data to back up and restore, in a table a new database has empty.</summary>
    private async Task AddPlanAsync(string name)
    {
        await using var dbContext = _database.CreateDbContext();
        dbContext.SavedPlans.Add(new SavedPlan { Name = name, SavedAt = new DateTime(2026, 11, 28, 7, 0, 0) });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<List<string>> PlanNamesAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        return await dbContext.SavedPlans.OrderBy(p => p.Name).Select(p => p.Name).ToListAsync(Cancellation);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var dbContext = _database.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync(sql, Cancellation);
    }
}
