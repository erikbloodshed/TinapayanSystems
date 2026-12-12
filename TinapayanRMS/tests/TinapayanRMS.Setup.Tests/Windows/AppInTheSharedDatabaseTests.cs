using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>
/// The app itself in the database the shop's apps share as setup makes it (the repository's docs/adr/0004), on the tests'
/// own server: postgres's database, the app's role owning its section and let into nothing else. What the app does in a
/// database of its own, where its role may do anything, it has to do here too.
/// </summary>
[NotInParallel("SetupDatabase")]
[ClassDataSource<ScratchPostgres>(Shared = SharedType.PerClass)]
public class AppInTheSharedDatabaseTests(ScratchPostgres server) : IDisposable
{
    private const string Database = "tinapayan";
    private const string Earlier = "tinapayanrms";
    private const string Role = "tinapayanrms";
    private const string Reader = "tinapayanrms_reader";

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-app-in-shared-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private string As(string role, string database) => new NpgsqlConnectionStringBuilder
    {
        Host = "localhost",
        Port = server.As(role).Port,
        Database = database,
        Username = role,
        Passfile = server.As(role).PassFile,
        Pooling = false,
    }.ConnectionString;

    private DbContexts App => new(As(Role, Database));

    [Test]
    public async Task The_data_is_moved_in_then_opened_backed_up_restored_and_started_over_beside_another_apps()
    {
        await MakeAsSetupDoesAsync();
        var backupsFolder = Path.Combine(root, "Backups");
        await using (var earlier = new DbContexts(As(Role, Earlier)).CreateDbContext())
        {
            await earlier.Database.MigrateAsync(Cancellation);
            await AddAsync(earlier, "Breads");
        }

        using var backups = new DatabaseBackups(App, backupsFolder);
        var updater = new DatabaseUpdater(App, backups, Earlier);

        (await updater.UpdateAsync(null, Cancellation)).Moved!.From.Should().Be(Earlier);
        (await updater.UpdateAsync(null, Cancellation)).Should().Be(new DatabaseUpdate(0, null, Created: false), "it opens as it is the next time");
        (await NamesAsync()).Should().Equal("Breads");

        var taken = await backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await using (var dbContext = App.CreateDbContext())
        {
            await AddAsync(dbContext, "Cakes");
        }

        await backups.RestoreAsync(taken, Cancellation);
        (await NamesAsync()).Should().Equal("Breads");
        (await backups.ProveAsync(taken, Cancellation)).Updates.Should().BeGreaterThan(0);
        await backups.AnalyzeAsync(Cancellation);
        (await ReadAsync(As(Reader, Database), "SELECT count(*) FROM rms.raw_material_categories")).Should().Be(1L, "the Recipe API reads a restored section too");

        await backups.StartOverAsync(Cancellation);
        (await NamesAsync()).Should().BeEmpty();
        (await ReadAsync(As("postgres", Database), "SELECT count(*) FROM sms.orders")).Should().Be(1L);
        (await ReadAsync(As("postgres", "postgres"), "SELECT pg_get_userbyid(datdba)::text FROM pg_database WHERE datname = 'tinapayan'")).Should().Be("postgres");
    }

    [Test]
    public async Task A_new_shops_section_is_given_every_update()
    {
        await MakeAsSetupDoesAsync();
        using var backups = new DatabaseBackups(App, Path.Combine(root, "Backups"));

        var update = await new DatabaseUpdater(App, backups, Earlier).UpdateAsync(null, Cancellation);

        update.Applied.Should().BeGreaterThan(0);
        (await NamesAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task From_another_PC_a_section_with_nothing_in_it_is_left_for_the_PC_that_holds_it()
    {
        await MakeAsSetupDoesAsync();
        await File.AppendAllTextAsync(Path.Combine(server.Data, "pg_hba.conf"), "host all tinapayanrms samenet scram-sha-256\n", Cancellation);
        await ReadAsync(As("postgres", "postgres"), "SELECT pg_reload_conf()");

        // The PC's loopback by an address that isn't one an app takes for its own PC's, so it's another PC's as far as it can tell.
        var there = new DbContexts(new NpgsqlConnectionStringBuilder(As(Role, Database)) { Host = "127.0.0.2", Passfile = null, Password = server.Password }.ConnectionString);
        using var backups = new DatabaseBackups(there, Path.Combine(root, "Backups"));
        var opening = () => new DatabaseUpdater(there, backups).UpdateAsync(null, Cancellation);

        (await opening.Should().ThrowAsync<BusinessRuleException>()).Which.Message.Should().Contain("Install or update the app on 127.0.0.2 first");
        (await ReadAsync(As("postgres", Database), "SELECT count(*) FROM pg_tables WHERE schemaname = 'rms'")).Should().Be(0L, "the next update there would take it for the app's data");

        // Once it's there, it opens from here too.
        using var here = new DatabaseBackups(App, Path.Combine(root, "Backups"));
        await new DatabaseUpdater(App, here, Earlier).UpdateAsync(null, Cancellation);
        (await opening()).Applied.Should().Be(0);
    }

    // The roles and the shared database, with another app's section in it, by setup's own steps.
    private async Task MakeAsSetupDoesAsync()
    {
        var superuser = server.As("postgres");
        foreach (var drop in (string[])[$"DROP DATABASE IF EXISTS {Database} WITH (FORCE)", $"DROP DATABASE IF EXISTS {Earlier} WITH (FORCE)", $"DROP ROLE IF EXISTS {Role}, {Reader}, tinapayansms",
            $"CREATE ROLE {Role} LOGIN CREATEDB PASSWORD '{server.Password}'", $"CREATE ROLE {Reader} LOGIN PASSWORD '{server.Password}'", "CREATE ROLE tinapayansms LOGIN"])
        {
            await ReadAsync(As("postgres", "postgres"), drop);
        }

        var context = new TransactionContext(Path.Combine(root, "rollback"), null) { RetryDelays = [], Windows = new FakeWindows().Ports };
        var outcome = await new TransactionRunner(context, Path.Combine(root, "journal.jsonl")).RunAsync(
            [
                new MakeSectionStep(superuser, Database, isShared: true, "sms", "tinapayansms", "Another app's section"),
                new MakeSectionStep(superuser, Database, isShared: true, "rms", Role, "The app's section"),
                new ReaderAccessStep(superuser, Database, "rms", Role, Reader, "Letting the reader in"),
            ], "tests", null, Cancellation);
        outcome.Result.Should().Be(TransactionResult.Committed, outcome.Failure?.Message);
        await ReadAsync(As("postgres", Database), "CREATE TABLE sms.orders (id int); INSERT INTO sms.orders VALUES (1)");
    }

    private static async Task AddAsync(TinapayanRMSDbContext dbContext, string name)
    {
        dbContext.RawMaterialCategories.Add(new RawMaterialCategory { Name = name, Type = RawMaterialCategoryType.Ingredient });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<List<string>> NamesAsync()
    {
        await using var dbContext = App.CreateDbContext();
        return await dbContext.RawMaterialCategories.Select(category => category.Name).ToListAsync(Cancellation);
    }

    private static async Task<object?> ReadAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // The test's own SQL.
        command.CommandText = sql;
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync(Cancellation);
    }

    private sealed class DbContexts(string connectionString) : IDbContextFactory<TinapayanRMSDbContext>
    {
        public TinapayanRMSDbContext CreateDbContext() => new(TinapayanRMSDbContext.CreateOptions(connectionString));
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
