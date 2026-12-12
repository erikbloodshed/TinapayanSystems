using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Infrastructure.Services;
using TinapayanMMS.Infrastructure.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.Infrastructure.Tests.Services;

/// <summary>
/// DatabaseUpdater, which setup's --update-database and MMS Server's start both run (docs/adr/0031): a database behind is
/// backed up, then brought up to this build, and setup is told which backup; a new one is made; one a newer server updated
/// is refused. Each test but the last works on a scratch database of its own, made and dropped here.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class DatabaseUpdaterTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    // Unpooled, so no connection is left open to keep the scratch database from being dropped.
    private string ScratchConnectionString =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "tinapayanmms_test_infrastructure_updater", Pooling = false }.ConnectionString;

    [Before(Test)]
    public Task DropScratchBeforeAsync() => DropScratchAsync();

    [After(Test)]
    public Task DropScratchAfterAsync() => DropScratchAsync();

    private async Task DropScratchAsync()
    {
        await using var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString));
        await dbContext.Database.EnsureDeletedAsync(Cancellation);
    }

    private static List<string> AllUpdates()
    {
        using var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions("Host=localhost"));
        return [.. dbContext.Database.GetMigrations()];
    }

    [Test]
    public async Task A_database_behind_is_backed_up_then_brought_up_to_this_build_saying_which_backup()
    {
        var updates = AllUpdates();
        await using (var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString)))
        {
            await dbContext.GetService<IMigrator>().MigrateAsync(updates[^2], cancellationToken: Cancellation);
        }

        var backups = new RecordingBackups();
        var update = await new DatabaseUpdater(new ScratchFactory(ScratchConnectionString), backups).EnsureUpToDateAsync(Cancellation);

        update.Applied.Should().Equal(updates[^1]);
        backups.Reasons.Should().Equal("before-update");
        update.BackupPath.Should().Be(backups.Taken.Single());
        await using var updated = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString));
        (await updated.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_database_from_before_mms_had_a_section_becomes_it_after_a_backup()
    {
        await using (var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString)))
        {
            await dbContext.Database.MigrateAsync(Cancellation);
            await dbContext.Database.ExecuteSqlRawAsync("DROP SCHEMA public; ALTER SCHEMA mms RENAME TO public", Cancellation);
        }

        var backups = new RecordingBackups();
        var updater = new DatabaseUpdater(new ScratchFactory(ScratchConnectionString), backups);
        var update = await updater.EnsureUpToDateAsync(Cancellation);

        update.Applied.Should().BeEmpty("its tables were moved, and it lacked nothing else");
        backups.Reasons.Should().Equal("before-update");
        await using var moved = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString));
        (await moved.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
        (await moved.Locations.CountAsync(Cancellation)).Should().Be(1, "the Warehouse a migration adds came along");
        (await updater.EnsureUpToDateAsync(Cancellation)).BackupPath.Should().BeNull("it's done once");
    }

    [Test]
    public async Task Two_servers_starting_on_a_database_from_before_the_section_take_turns()
    {
        await using (var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString)))
        {
            await dbContext.Database.MigrateAsync(Cancellation);
            await dbContext.Database.ExecuteSqlRawAsync("DROP SCHEMA public; ALTER SCHEMA mms RENAME TO public", Cancellation);
        }

        var backups = new RecordingBackups();
        await Task.WhenAll(
            new DatabaseUpdater(new ScratchFactory(ScratchConnectionString), backups).EnsureUpToDateAsync(Cancellation),
            new DatabaseUpdater(new ScratchFactory(ScratchConnectionString), backups).EnsureUpToDateAsync(Cancellation));

        backups.Reasons.Should().Equal(["before-update"], "the second finds it done");
    }

    [Test]
    public async Task A_new_database_is_made_with_every_update_and_nothing_to_back_up()
    {
        var backups = new RecordingBackups();

        var update = await new DatabaseUpdater(new ScratchFactory(ScratchConnectionString), backups).EnsureUpToDateAsync(Cancellation);

        update.Applied.Should().Equal(AllUpdates());
        update.BackupPath.Should().BeNull();
        backups.Reasons.Should().BeEmpty();
    }

    [Test]
    public async Task A_database_a_newer_server_updated_is_refused()
    {
        await using (var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString)))
        {
            await dbContext.Database.MigrateAsync(Cancellation);
            await dbContext.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_FromANewerServer', '11.0.0')", Cancellation);
        }

        var updating = () => new DatabaseUpdater(new ScratchFactory(ScratchConnectionString), new RecordingBackups()).EnsureUpToDateAsync(Cancellation);

        (await updating.Should().ThrowAsync<BusinessRuleException>()).WithMessage(DatabaseUpdater.TooNewText);
    }

    [Test]
    public async Task A_database_up_to_date_has_nothing_to_do()
    {
        var backups = new RecordingBackups();

        var update = await new DatabaseUpdater(new ScratchFactory(ConnectionString), backups).EnsureUpToDateAsync(Cancellation);

        update.Applied.Should().BeEmpty();
        update.BackupPath.Should().BeNull();
        backups.Reasons.Should().BeEmpty();
    }

    private sealed class ScratchFactory(string connectionString) : IDbContextFactory<TinapayanMMSDbContext>
    {
        public TinapayanMMSDbContext CreateDbContext() => new(TinapayanMMSDbContext.CreateOptions(connectionString));
    }

    private sealed class RecordingBackups : IServerBackups
    {
        public List<string> Reasons { get; } = [];

        public List<string> Taken { get; } = [];

        public string Folder => Path.GetTempPath();

        public Task<string> BackUpAsync(string reason, CancellationToken cancellationToken)
        {
            var path = Path.Combine(Folder, $"updater-test_{reason}.backup");
            Reasons.Add(reason);
            Taken.Add(path);
            return Task.FromResult(path);
        }

        public IReadOnlyList<BackupFile> List() => [];
    }
}
