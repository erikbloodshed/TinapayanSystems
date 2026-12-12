using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Respawn;
using TUnit.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanRMS.Infrastructure;

namespace TinapayanRMS.Tests.Common.Fixtures;

/// <summary>
/// Integration tests run against a test database of their project's own (never the
/// developer's real "tinapayanrms" one), migrated once per test run and reset between
/// tests with Respawn. Each test project that uses one names it in its own DatabaseFixture,
/// since `dotnet test --solution` runs the test projects side by side and a shared database
/// would be reset under another project's running test. No table carries migration-seeded
/// baseline rows the tests rely on (UnitOfMeasure is fully user-managed, with no protected/well-known
/// ids), so every table -- units_of_measure included -- gets the same full Respawn reset.
/// <para>
/// TUnit makes one for each key a class's keyed ClassDataSource names (its DatabaseCollection), so a project with several
/// database collections has one of these for each, and each takes a database of its own: the first the project's name,
/// the next ones that name with _2, _3 and so on. The collections then run side by side, where one database would make
/// every database test of a project run after the other. TUnit initializes it before its first test.
/// </para>
/// </summary>
public abstract class DatabaseFixtureBase : IAsyncInitializer, IAsyncDisposable
{
    private static readonly string[] TablesExcludedFromReset = ["__EFMigrationsHistory"];

    /// <summary>How many fixtures of this run have taken each project's database name.</summary>
    private static readonly ConcurrentDictionary<string, int> FixturesByName = new();

    private Respawner _respawner = null!;

    public string ConnectionString { get; }

    protected DatabaseFixtureBase(string databaseName)
    {
        var number = FixturesByName.AddOrUpdate(databaseName, 1, (_, taken) => taken + 1);
        if (number > 1)
        {
            databaseName = $"{databaseName}_{number}";
        }

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        var builder = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Default"))
        {
            Database = databaseName,
            SearchPath = TinapayanRMSDbContext.Section,
        };

        ConnectionString = builder.ConnectionString;
    }

    public async Task InitializeAsync()
    {
        await using (var dbContext = new TinapayanRMSDbContext(TinapayanRMSDbContext.CreateOptions(ConnectionString)))
        {
            // A database an earlier run left is emptied before it's migrated. The reset between tests empties data_upgrades
            // with the rest (the upgrade tests need it empty), so migrating makes every data upgrade again, and on the rows
            // the last run's last test left one can fail: a folder already named as one ProductFoldersUpgrade files a
            // category's products in breaks its unique index, and every test of the collection with it (2026-11-18). On empty
            // tables they make nothing, as on a new PC's databases.
            if (await dbContext.Database.CanConnectAsync() && (await dbContext.Database.GetAppliedMigrationsAsync()).Any())
            {
                await using var leftover = new NpgsqlConnection(ConnectionString);
                await leftover.OpenAsync();
                await (await CreateRespawnerAsync(leftover)).ResetAsync(leftover);
            }

            // Nor are the tables a run from before the section (2026-12-12) left where they were then: the app refuses a
            // database with its tables in both places.
            if (await dbContext.Database.CanConnectAsync() && await DatabaseSections.IsSetUpAsync(DatabaseSections.AtEarlier(ConnectionString), CancellationToken.None))
            {
                await dbContext.Database.ExecuteSqlRawAsync("DROP SCHEMA public CASCADE; CREATE SCHEMA public");
            }

            await dbContext.Database.MigrateAsync();
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await CreateRespawnerAsync(connection);
    }

    /// <summary>
    /// What empties every table of the database as it now is, but the migrations' history: a DELETE of each, in the order
    /// their foreign keys allow, not Respawn's one TRUNCATE of them all. A test leaves a handful of rows, which a DELETE
    /// clears in about a millisecond, where a TRUNCATE gives each of the 27 tables new files and took about 0.3 s a test,
    /// three times the median test (2026-11-23: Presentation.Tests went from 211 s to 90 s, Infrastructure.Tests from
    /// 217 s to about 120 s). Neither restarts the ids.
    /// </summary>
    private static Task<Respawner> CreateRespawnerAsync(NpgsqlConnection connection) =>
        Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = [TinapayanRMSDbContext.Section],
            TablesToIgnore = [.. TablesExcludedFromReset.Select(t => new Respawn.Graph.Table(t))],
            FormatDeleteStatement = table => $"DELETE FROM {table.GetFullName('"')};",
        });

    /// <summary>
    /// Empties every table. The deletes wait for the locks any write still running holds, such as a background save the
    /// last test left going; PostgreSQL ends one of the two as a deadlock when they cross, so it's tried again.
    /// </summary>
    public async Task ResetAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = new NpgsqlConnection(ConnectionString);
                await connection.OpenAsync();
                await _respawner.ResetAsync(connection);
                return;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DeadlockDetected && attempt < 5)
            {
                await Task.Delay(100 * attempt);
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
