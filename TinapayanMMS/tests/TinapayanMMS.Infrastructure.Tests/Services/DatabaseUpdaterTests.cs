using System.Security.AccessControl;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Infrastructure.Services;
using TinapayanMMS.Infrastructure.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.Infrastructure.Tests.Services;

/// <summary>
/// DatabaseUpdater, which setup's --update-database and MMS Server's start both run (docs/adr/0031): a database behind is
/// backed up, then brought up to this build, and setup is told which backup; a new one is made; one a newer server updated
/// is refused; and the data MMS had in a database to itself is moved into the one the business's apps share. Most work on
/// scratch databases of their own, made and dropped here.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class DatabaseUpdaterTests(DatabaseFixture fixture) : PersistenceTestBase(fixture), IDisposable
{
    private const string EarlierName = "tinapayanmms_test_infrastructure_updater_earlier";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tinapayanmms-updater-tests", Guid.NewGuid().ToString("N"));

    private DatabaseBackups _backups = null!;

    private string EarlierConnectionString => new NpgsqlConnectionStringBuilder(ScratchConnectionString) { Database = EarlierName }.ConnectionString;

    // Unpooled, so no connection is left open to keep the scratch database from being dropped.
    private string ScratchConnectionString =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "tinapayanmms_test_infrastructure_updater", Pooling = false }.ConnectionString;

    [Before(Test)]
    public Task DropScratchBeforeAsync()
    {
        _backups = new DatabaseBackups(new ScratchFactory(ScratchConnectionString), _folder);
        return DropScratchAsync();
    }

    [After(Test)]
    public async Task DropScratchAfterAsync()
    {
        await DropScratchAsync();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        _backups?.Dispose();
    }

    // Not EnsureDeleted: Npgsql drops WITH (FORCE), which also tries to end an autovacuum worker, and an account that isn't
    // a superuser may not. A plain drop stops the worker itself; this account's own connections are ended first.
    private async Task DropScratchAsync()
    {
        var scratch = new NpgsqlConnectionStringBuilder(ScratchConnectionString).Database!;
        var maintenance = new NpgsqlConnectionStringBuilder(ScratchConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync(Cancellation);
        foreach (var name in new[] { scratch, EarlierName })
        {
            await using var disconnect = new NpgsqlCommand(
                "SELECT pg_terminate_backend(pid, 5000) FROM pg_stat_activity "
                + "WHERE datname = @name AND backend_type = 'client backend' AND usename = current_user",
                connection);
            disconnect.Parameters.AddWithValue("name", name);
            await disconnect.ExecuteNonQueryAsync(Cancellation);
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\"", connection);
            await drop.ExecuteNonQueryAsync(Cancellation);
        }
    }

    private static List<string> AllUpdates()
    {
        using var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions("Host=localhost"));
        return [.. dbContext.Database.GetMigrations()];
    }

    private DatabaseUpdater Updater(string? moveFrom = null) => new(new ScratchFactory(ScratchConnectionString), _backups, moveFrom);

    private TinapayanMMSDbContext Scratch() => new(TinapayanMMSDbContext.CreateOptions(ScratchConnectionString));

    private TinapayanMMSDbContext Earlier() => new(TinapayanMMSDbContext.CreateOptions(EarlierConnectionString));

    [Test]
    public async Task A_database_behind_is_backed_up_then_brought_up_to_this_build_saying_which_backup()
    {
        await using (var dbContext = Scratch())
        {
            await dbContext.GetService<IMigrator>().MigrateAsync(AllUpdates()[^2], cancellationToken: Cancellation);
        }

        var update = await Updater().UpdateAsync(applying: null, Cancellation);

        update.Applied.Should().Be(1);
        update.Backup!.Kind.Should().Be(BackupKind.BeforeUpdate);
        File.Exists(update.Backup.Path).Should().BeTrue();
        await using var updated = Scratch();
        (await updated.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_database_from_before_mms_had_a_section_becomes_it_after_a_backup()
    {
        await MakeAsBeforeTheSectionAsync(Scratch());

        var update = await Updater().UpdateAsync(applying: null, Cancellation);

        update.Applied.Should().Be(1, "its tables were moved, and it lacked nothing else");
        update.Backup.Should().NotBeNull();
        await using var moved = Scratch();
        (await moved.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
        (await moved.Locations.CountAsync(Cancellation)).Should().Be(1, "the Warehouse a migration adds came along");
        (await Updater().UpdateAsync(applying: null, Cancellation)).Backup.Should().BeNull("it is done once");
    }

    [Test]
    public async Task Two_servers_starting_on_a_database_from_before_the_section_take_turns()
    {
        await MakeAsBeforeTheSectionAsync(Scratch());

        var updates = await Task.WhenAll(Updater().UpdateAsync(applying: null, Cancellation), Updater().UpdateAsync(applying: null, Cancellation));

        updates.Count(update => update.Backup is not null).Should().Be(1, "the second finds it done");
    }

    [Test]
    public async Task A_new_database_is_made_with_every_update_and_nothing_to_back_up()
    {
        var update = await Updater().UpdateAsync(applying: null, Cancellation);

        update.Should().Be(new DatabaseUpdate(AllUpdates().Count, Backup: null, Created: true));
        _backups.List().Should().BeEmpty();
    }

    [Test]
    public async Task The_data_is_moved_in_from_the_database_mms_had_to_itself_once_and_that_one_is_kept_read_only()
    {
        await MakeAsBeforeTheSectionAsync(Earlier());
        await using (var made = Scratch())
        {
            // As setup makes the shared database: there, with nothing of MMS's in it yet.
            await made.GetService<IRelationalDatabaseCreator>().CreateAsync(Cancellation);
        }

        var update = await Updater(EarlierName).UpdateAsync(applying: null, Cancellation);

        update.Moved!.From.Should().Be(EarlierName);
        File.Exists(update.Moved.Backup.Path).Should().BeTrue();
        await using var moved = Scratch();
        (await moved.Locations.CountAsync(Cancellation)).Should().Be(1);
        await using var earlier = Earlier();
        var saving = () => earlier.Database.ExecuteSqlRawAsync("DELETE FROM public.locations", Cancellation);
        (await saving.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ReadOnlySqlTransaction);
        (await Updater(EarlierName).UpdateAsync(applying: null, Cancellation)).Moved.Should().BeNull("it is done once");
    }

    [Test]
    public async Task A_database_a_newer_server_updated_is_refused()
    {
        await using (var dbContext = Scratch())
        {
            await dbContext.Database.MigrateAsync(Cancellation);
            await dbContext.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_FromANewerServer', '11.0.0')", Cancellation);
        }

        var updating = () => Updater().UpdateAsync(applying: null, Cancellation);

        (await updating.Should().ThrowAsync<BusinessRuleException>()).WithMessage(DatabaseBackups.App.Words.DatabaseFromLaterVersionText);
    }

    [Test]
    public async Task A_database_up_to_date_has_nothing_to_do()
    {
        var update = await new DatabaseUpdater(new ScratchFactory(ConnectionString), _backups).UpdateAsync(applying: null, Cancellation);

        update.Should().Be(new DatabaseUpdate(Applied: 0, Backup: null, Created: false));
        _backups.List().Should().BeEmpty();
    }

    /// <summary>
    /// The backups folder is the service's, closed by its setup to other Windows users: a backup by another account (setup's
    /// --update-database, run by an administrator) leaves who may use it as it was.
    /// </summary>
    [Test]
    public async Task A_backup_leaves_the_folders_permissions_to_setup()
    {
        Directory.CreateDirectory(_folder);
        var before = new DirectoryInfo(_folder).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        await Updater().UpdateAsync(applying: null, Cancellation);

        IServerBackups server = _backups;
        var path = await server.BackUpAsync(BackupKind.Manual, Cancellation);

        server.List().Should().ContainSingle().Which.Name.Should().Be(Path.GetFileName(path));
        new DirectoryInfo(_folder).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access).Should().Be(before);
    }

    private static async Task MakeAsBeforeTheSectionAsync(TinapayanMMSDbContext made)
    {
        await using (made)
        {
            await made.Database.MigrateAsync(Cancellation);
            await made.Database.ExecuteSqlRawAsync("DROP SCHEMA public; ALTER SCHEMA mms RENAME TO public", Cancellation);
        }
    }

    private sealed class ScratchFactory(string connectionString) : IDbContextFactory<TinapayanMMSDbContext>
    {
        public TinapayanMMSDbContext CreateDbContext() => new(TinapayanMMSDbContext.CreateOptions(connectionString));
    }
}
