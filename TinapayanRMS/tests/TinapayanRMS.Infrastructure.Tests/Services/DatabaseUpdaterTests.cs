using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Infrastructure.Upgrades;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Services;

/// <summary>
/// The app bringing its own database up to its version as it opens: nothing done to one that's current, a backup then the
/// updates for one that's behind, a new one made, and one a newer copy updated, or someone else's, left alone. Each test
/// has a database of its own (ThrowawayDatabase) and a backups folder of its own, as DatabaseBackupsTests have.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public sealed class DatabaseUpdaterTests(DatabaseFixture fixture) : IAsyncDisposable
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

    private DatabaseUpdater CreateUpdater(IDatabaseBackups? backups = null) => new(_database.CreateDbContextFactory(), backups ?? _backups);

    private async Task<string[]> MigrationsAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        return [.. dbContext.Database.GetMigrations()];
    }

    private async Task<List<string>> AppliedAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        return [.. await dbContext.Database.GetAppliedMigrationsAsync(Cancellation)];
    }

    private async Task TakeBackOneMigrationAsync()
    {
        var migrations = await MigrationsAsync();
        await using var dbContext = _database.CreateDbContext();
        await dbContext.GetService<IMigrator>().MigrateAsync(migrations[^2], cancellationToken: Cancellation);
    }

    // Not EnsureDeleted: Npgsql drops WITH (FORCE), which also tries to end an autovacuum worker, and an account that isn't
    // a superuser may not (ThrowawayDatabase drops the same way).
    private async Task DropDatabaseAsync()
    {
        NpgsqlConnection.ClearAllPools();
        var maintenance = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = new NpgsqlCommand($"DROP DATABASE \"{_database.Name}\"", connection);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var dbContext = _database.CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync(sql, Cancellation);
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

    /// <summary>
    /// The database as a copy of the app before the "2026-11-09 innovation stage" upgrade left it, with a product still
    /// stored in Innovation's former stage, and the upgrade not recorded: as if the app had just gained it, its migration
    /// (InitialCreate) long applied.
    /// </summary>
    private async Task ForgetInnovationUpgradeAsync()
    {
        await using (var dbContext = _database.CreateDbContext())
        {
            dbContext.Products.Add(new Product { Name = "Ube Pandesal", Stage = ProductStage.Innovation });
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

    // An upgrade the app gained after its migration ran here: with no migration to apply, only a migrate makes it, so it
    // counts as an update, a backup first (DataUpgrades.OverdueAsync).
    [Test]
    public async Task A_data_upgrade_added_after_its_migration_ran_is_made_after_a_backup()
    {
        await ForgetInnovationUpgradeAsync();
        var told = 0;

        var update = await CreateUpdater().UpdateAsync(count => told = count, Cancellation);

        (update.Applied, update.Created).Should().Be((1, false));
        told.Should().Be(1, "the panel says it's updating");
        update.Backup.Should().NotBeNull().And.Match<DatabaseBackup>(b => b.Kind == BackupKind.BeforeUpdate);
        (await InnovationUpgradeAsync()).Should().BeEquivalentTo((Stages: new List<string> { "Innovation" }, Recorded: true));

        (await CreateUpdater().UpdateAsync(null, Cancellation)).Applied.Should().Be(0, "made once, it's recorded");
    }

    [Test]
    public async Task A_database_already_up_to_date_is_left_alone_with_no_backup()
    {
        var told = 0;

        var update = await CreateUpdater().UpdateAsync(_ => told++, Cancellation);

        update.Should().Be(new DatabaseUpdate(0, null, Created: false));
        told.Should().Be(0, "nothing was applied, so the panel never says it's updating");
        _backups.List().Should().BeEmpty();
    }

    [Test]
    public async Task A_database_behind_is_backed_up_then_brought_up_to_date_with_its_data_kept()
    {
        var migrations = await MigrationsAsync();
        Skip.When(migrations.Length < 2, "There's only one migration so far, so no earlier version of the database.");
        await TakeBackOneMigrationAsync();
        await AddCategoryAsync("Breads");
        int? told = null;

        var update = await CreateUpdater().UpdateAsync(count => told = count, Cancellation);

        update.Applied.Should().Be(1);
        told.Should().Be(1);
        update.Backup.Should().NotBeNull();
        update.Backup!.Kind.Should().Be(BackupKind.BeforeUpdate);
        _backups.List().Should().ContainSingle(b => b.Kind == BackupKind.BeforeUpdate);
        (await AppliedAsync()).Should().Equal(migrations);
        (await CategoryNamesAsync()).Should().Equal("Breads");
    }

    [Test]
    public async Task The_backup_before_an_update_is_of_the_database_as_it_was_and_restores_it()
    {
        var migrations = await MigrationsAsync();
        Skip.When(migrations.Length < 2, "There's only one migration so far, so no earlier version of the database.");
        await TakeBackOneMigrationAsync();

        var update = await CreateUpdater().UpdateAsync(null, Cancellation);

        var header = await _backups.InspectAsync(update.Backup!, Cancellation);
        header.DatabaseName.Should().Be(_database.Name);
        var restored = await _backups.RestoreAsync(update.Backup!, Cancellation);
        restored.UpdatesApplied.Should().Be(1, "it held the database from before the update");
    }

    [Test]
    public async Task A_backup_that_cant_be_taken_stops_the_update_with_nothing_applied()
    {
        var migrations = await MigrationsAsync();
        Skip.When(migrations.Length < 2, "There's only one migration so far, so no earlier version of the database.");
        await TakeBackOneMigrationAsync();
        // pg_dump with no password to be had, as another Windows user or a lost pgpass.conf comes to.
        var noPassword = new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Passfile = Path.Combine(_folder, "no such file.conf") };
        using var cantBackUp = new DatabaseBackups(
            new SharedTransactionDbContextFactory(noPassword.ConnectionString), _folder, toolTimeout: TimeSpan.FromSeconds(30));

        var update = () => CreateUpdater(cantBackUp).UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<Exception>();
        (await AppliedAsync()).Should().Equal(migrations[..^1], "no update goes ahead without a way back");
    }

    [Test]
    public async Task A_database_a_newer_copy_updated_is_refused_and_left_as_it_was()
    {
        await AddCategoryAsync("Breads");
        await ExecuteAsync("""INSERT INTO "__EFMigrationsHistory" (migration_id, product_version) VALUES ('99991231000000_FromTheFuture', '99.0.0')""");

        var update = () => CreateUpdater().UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.DatabaseFromLaterVersionText);
        (await AppliedAsync()).Should().Contain("99991231000000_FromTheFuture");
        (await CategoryNamesAsync()).Should().Equal("Breads");
        _backups.List().Should().BeEmpty();
    }

    // The upgrades of 2026-12-03 and 2026-12-04 went with the columns they read (DropLegacyColumns), and an upgrade runs after
    // every migration, so on a database from before them they'd find nothing to read and its prices would lose their packs.
    [Test]
    public async Task A_database_from_before_the_oldest_update_this_copy_can_bring_up_is_refused_and_left_as_it_was()
    {
        var migrations = await MigrationsAsync();
        var before = migrations[Array.IndexOf(migrations, DataUpgrades.OldestUpdatable) - 1];
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.GetService<IMigrator>().MigrateAsync(before, cancellationToken: Cancellation);
        }

        var update = () => CreateUpdater().UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.DatabaseTooOldText);
        (await AppliedAsync()).Should().Equal(migrations[..(Array.IndexOf(migrations, before) + 1)]);
        _backups.List().Should().BeEmpty("nothing was changed, so nothing needed a way back");
    }

    // Its migrations are all there, but its seeding never finished: no copy of this version can make the retired upgrade.
    [Test]
    public async Task A_database_without_an_upgrade_this_copy_retired_is_refused_and_left_as_it_was()
    {
        await ExecuteAsync("DELETE FROM data_upgrades WHERE id = '2026-12-04 packaging line units'");

        var update = () => CreateUpdater().UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.DatabaseTooOldText);
        _backups.List().Should().BeEmpty("nothing was changed, so nothing needed a way back");
    }

    [Test]
    public async Task A_database_not_there_yet_is_made_with_every_update()
    {
        await DropDatabaseAsync();

        var update = await CreateUpdater().UpdateAsync(null, Cancellation);

        update.Created.Should().BeTrue();
        update.Backup.Should().BeNull();
        (await AppliedAsync()).Should().Equal(await MigrationsAsync());
    }

    [Test]
    public async Task A_database_from_before_the_app_had_a_section_becomes_it_after_a_backup()
    {
        await AddCategoryAsync("Breads");
        await _database.MoveOutOfItsSectionAsync(Cancellation);

        var told = 0;
        var update = await CreateUpdater().UpdateAsync(updates => told = updates, Cancellation);

        update.Applied.Should().Be(1, "its tables were moved, and it lacked nothing else");
        told.Should().Be(1);
        update.Backup!.Kind.Should().Be(BackupKind.BeforeUpdate);
        (await CategoryNamesAsync()).Should().Equal("Breads");
        await ExecuteAsync("CREATE TABLE public.left_out (id integer)");
        (await CreateUpdater().UpdateAsync(null, Cancellation)).Applied.Should().Be(0, "it's done once");
        await _backups.RestoreAsync(update.Backup, Cancellation);
        (await CategoryNamesAsync()).Should().Equal(["Breads"], "the backup from before is a way back to the data");
    }

    [Test]
    public async Task Two_copies_opening_a_database_from_before_the_section_take_turns_and_the_second_finds_it_done()
    {
        await AddCategoryAsync("Breads");
        await _database.MoveOutOfItsSectionAsync(Cancellation);

        var updates = await Task.WhenAll(CreateUpdater().UpdateAsync(null, Cancellation), CreateUpdater().UpdateAsync(null, Cancellation));

        updates.Select(update => update.Applied).Should().BeEquivalentTo([0, 1]);
        (await CategoryNamesAsync()).Should().Equal("Breads");
    }

    [Test]
    public async Task A_database_with_the_apps_tables_both_in_its_section_and_where_they_were_is_refused()
    {
        await AddCategoryAsync("Breads");
        await _database.MoveOutOfItsSectionAsync(Cancellation);
        await using (var dbContext = _database.CreateDbContext())
        {
            // What dotnet ef database update did to one, filling the section beside the data.
            await dbContext.Database.MigrateAsync(Cancellation);
        }

        var update = () => CreateUpdater().UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<BusinessRuleException>().WithMessage(DatabaseUpdater.InTwoPlacesText);
    }

    [Test]
    public async Task Dotnet_ef_wont_update_a_database_from_before_the_section()
    {
        await using (var taken = DesignTimeContext())
        {
            (await taken.Database.GetAppliedMigrationsAsync(Cancellation)).Should().NotBeEmpty("one the app has taken in is its to update");
        }

        await _database.MoveOutOfItsSectionAsync(Cancellation);
        await using var dbContext = DesignTimeContext();

        var migrate = () => dbContext.Database.MigrateAsync(Cancellation);

        await migrate.Should().ThrowAsync<InvalidOperationException>().WithMessage(EarlierTablesGuard.NotTakenInText);
    }

    // As TinapayanRMSDbContextFactory makes it, on this test's database.
    private TinapayanRMSDbContext DesignTimeContext()
    {
        var options = new DbContextOptionsBuilder<TinapayanRMSDbContext>();
        TinapayanRMSDbContext.Configure(options, _database.ConnectionString);
        return new TinapayanRMSDbContext(options.AddInterceptors(new EarlierTablesGuard()).Options);
    }

    [Test]
    public async Task A_server_that_only_reads_finds_the_tables_before_and_after_they_have_a_section()
    {
        await AddCategoryAsync("Breads");
        var readOnly = ReadOnlyConnection.Of(_database.ConnectionString);
        async Task<List<string>> ReadAsync()
        {
            await using var dbContext = new TinapayanRMSDbContext(TinapayanRMSDbContext.CreateOptions(readOnly));
            return await dbContext.RawMaterialCategories.Select(category => category.Name).ToListAsync(Cancellation);
        }

        (await ReadAsync()).Should().Equal("Breads");
        await _database.MoveOutOfItsSectionAsync(Cancellation);
        (await ReadAsync()).Should().Equal("Breads");
    }

    [Test]
    public async Task A_database_holding_another_apps_section_is_given_this_apps_beside_it()
    {
        await DropDatabaseAsync();
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.GetService<IRelationalDatabaseCreator>().CreateAsync(Cancellation);
        }

        await ExecuteAsync("CREATE SCHEMA neighbour; CREATE TABLE neighbour.orders (id integer PRIMARY KEY); INSERT INTO neighbour.orders VALUES (1)");

        var update = await CreateUpdater().UpdateAsync(null, Cancellation);

        update.Applied.Should().Be((await MigrationsAsync()).Length);
        update.Backup.Should().BeNull();
        await ExecuteAsync("INSERT INTO neighbour.orders VALUES (2)");
    }

    /// <summary>
    /// The shared database as setup makes it for the app's first time in it (the repository's docs/adr/0004): this app's
    /// section, empty, beside another app's, and the public schema closed to it, which it isn't the owner of there.
    /// </summary>
    private async Task MakeTheSharedOneAsync()
    {
        await DropDatabaseAsync();
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.GetService<IRelationalDatabaseCreator>().CreateAsync(Cancellation);
        }

        await ExecuteAsync("REVOKE ALL ON SCHEMA public FROM PUBLIC, pg_database_owner; CREATE SCHEMA rms; CREATE SCHEMA neighbour; CREATE TABLE neighbour.orders (id integer PRIMARY KEY); INSERT INTO neighbour.orders VALUES (1)");
    }

    /// <summary>A database TinapayanRMS had to itself, with a category in it.</summary>
    private async Task<ThrowawayDatabase> MakeTheEarlierOneAsync(bool hasSection)
    {
        var earlier = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation);
        await using (var dbContext = earlier.CreateDbContext())
        {
            dbContext.RawMaterialCategories.Add(new RawMaterialCategory { Name = "Breads", Type = RawMaterialCategoryType.Ingredient });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        if (!hasSection)
        {
            await earlier.MoveOutOfItsSectionAsync(Cancellation);
        }

        return earlier;
    }

    private DatabaseUpdater MovingFrom(string earlier, IDatabaseBackups? backups = null) => new(_database.CreateDbContextFactory(), backups ?? _backups, earlier);

    private static async Task SaveInAsync(ThrowawayDatabase database, string section)
    {
        await using var dbContext = database.CreateDbContext();
        var save = $"UPDATE {section}.raw_material_categories SET name = name || '!'";
        await dbContext.Database.ExecuteSqlRawAsync(save, Cancellation);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task The_data_the_app_had_in_a_database_of_its_own_is_moved_into_its_section_once_and_kept_there_read_only(bool hasSection)
    {
        await MakeTheSharedOneAsync();
        await using var earlier = await MakeTheEarlierOneAsync(hasSection);
        var told = 0;

        var update = await MovingFrom(earlier.Name).UpdateAsync(count => told = count, Cancellation);

        told.Should().Be(1);
        update.Moved!.From.Should().Be(earlier.Name);
        update.Moved.Rows.Should().BeGreaterThan(1);
        update.Backup.Should().Match<DatabaseBackup>(backup => backup.Kind == BackupKind.BeforeUpdate && backup.DatabaseName == earlier.Name);
        (await CategoryNamesAsync()).Should().Equal("Breads");
        (await AppliedAsync()).Should().Equal(await MigrationsAsync());
        await ExecuteAsync("INSERT INTO neighbour.orders VALUES (2)");
        var save = () => SaveInAsync(earlier, hasSection ? "rms" : "public");
        (await save.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ReadOnlySqlTransaction, "what's saved there now would be left behind");

        await AddCategoryAsync("Cakes");
        (await MovingFrom(earlier.Name).UpdateAsync(null, Cancellation)).Should().Be(new DatabaseUpdate(0, null, Created: false));
        (await CategoryNamesAsync()).Should().Equal(["Breads", "Cakes"], "it's moved once");
    }

    [Test]
    public async Task With_nothing_to_move_the_section_is_given_every_update()
    {
        await MakeTheSharedOneAsync();

        var update = await MovingFrom("tinapayanrms_test_backup_none").UpdateAsync(null, Cancellation);

        update.Moved.Should().BeNull();
        update.Applied.Should().Be((await MigrationsAsync()).Length);
    }

    [Test]
    public async Task A_move_that_fails_leaves_the_section_empty_and_the_earlier_database_as_it_was()
    {
        await MakeTheSharedOneAsync();
        await using var earlier = await MakeTheEarlierOneAsync(hasSection: true);
        using var tooSlow = new DatabaseBackups(_database.CreateDbContextFactory(), _folder, toolTimeout: TimeSpan.FromMilliseconds(1));

        var update = () => MovingFrom(earlier.Name, tooSlow).UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<Exception>();
        await SaveInAsync(earlier, "rms");
        (await AppliedAsync()).Should().BeEmpty();
        (await MovingFrom(earlier.Name).UpdateAsync(null, Cancellation)).Moved.Should().NotBeNull("it's moved the next time");
        (await CategoryNamesAsync()).Should().Equal("Breads!");
    }

    /// <summary>The power cut as the app moved the data: the old database closed to saves, and nothing moved.</summary>
    [Test]
    public async Task A_move_cut_short_then_failing_opens_the_earlier_database_to_saves_again()
    {
        await MakeTheSharedOneAsync();
        await using var earlier = await MakeTheEarlierOneAsync(hasSection: true);
        await using (var dbContext = earlier.CreateDbContext())
        {
            var close = $"ALTER DATABASE {earlier.Name} SET default_transaction_read_only = on";
            await dbContext.Database.ExecuteSqlRawAsync(close, Cancellation);
        }

        using var tooSlow = new DatabaseBackups(_database.CreateDbContextFactory(), _folder, toolTimeout: TimeSpan.FromMilliseconds(1));
        var update = () => MovingFrom(earlier.Name, tooSlow).UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<Exception>();
        await SaveInAsync(earlier, "rms");
    }

    [Test]
    public async Task An_earlier_database_a_newer_copy_updated_is_refused_and_left_as_it_was()
    {
        await MakeTheSharedOneAsync();
        await using var earlier = await MakeTheEarlierOneAsync(hasSection: true);
        await using (var dbContext = earlier.CreateDbContext())
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                """INSERT INTO "__EFMigrationsHistory" (migration_id, product_version) VALUES ('99991231000000_FromTheFuture', '99.0.0')""", Cancellation);
        }

        var update = () => MovingFrom(earlier.Name).UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.DatabaseFromLaterVersionText);
        await SaveInAsync(earlier, "rms");
        _backups.List().Should().BeEmpty();
        (await AppliedAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task An_empty_database_is_given_every_update()
    {
        await DropDatabaseAsync();
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.GetService<IRelationalDatabaseCreator>().CreateAsync(Cancellation);
        }

        var update = await CreateUpdater().UpdateAsync(null, Cancellation);

        update.Created.Should().BeFalse();
        update.Applied.Should().Be((await MigrationsAsync()).Length);
        (await AppliedAsync()).Should().Equal(await MigrationsAsync());
    }

    [Test]
    public async Task A_database_with_tables_but_none_of_the_apps_updates_is_someone_elses_and_left_alone()
    {
        await DropDatabaseAsync();
        await using (var dbContext = _database.CreateDbContext())
        {
            await dbContext.GetService<IRelationalDatabaseCreator>().CreateAsync(Cancellation);
        }

        await ExecuteAsync("CREATE TABLE public.orders (id integer PRIMARY KEY)");

        var update = () => CreateUpdater().UpdateAsync(null, Cancellation);

        await update.Should().ThrowAsync<BusinessRuleException>().WithMessage(BackupTexts.Words.DatabaseNotThisAppsText);
        (await AppliedAsync()).Should().BeEmpty();
    }
}
