using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Respawn;
using TUnit.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.Infrastructure;

namespace TinapayanMMS.Tests.Common.Fixtures;

/// <summary>
/// A test project's own database on the PostgreSQL server (tests/CLAUDE.md), never the dev one: made and brought up to the
/// latest migration once per run, and emptied by Respawn before each test (<see cref="ResetAsync"/>). A second fixture of
/// the same name (another collection) gets a database of its own, numbered. TinapayanRMS's.
/// </summary>
public abstract class DatabaseFixtureBase : IAsyncInitializer, IAsyncDisposable
{
    private static readonly string[] TablesExcludedFromReset = ["__EFMigrationsHistory"];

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
            .AddJsonFile("server.json", optional: false)
            .Build();

        ConnectionString = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Default")) { Database = databaseName, SearchPath = TinapayanMMSDbContext.Section }.ConnectionString;
    }

    public async Task InitializeAsync()
    {
        await using (var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(ConnectionString)))
        {
            // What an earlier run left is emptied before the migrations run again.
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

    private static Task<Respawner> CreateRespawnerAsync(NpgsqlConnection connection) =>
        Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = [TinapayanMMSDbContext.Section],
            TablesToIgnore = [.. TablesExcludedFromReset.Select(t => new Respawn.Graph.Table(t))],
            FormatDeleteStatement = table => $"DELETE FROM {table.GetFullName('"')};",
        });

    public async Task ResetAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = new NpgsqlConnection(ConnectionString);
                await connection.OpenAsync();
                await _respawner.ResetAsync(connection);
                await ReseedAsync(connection);
                return;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DeadlockDetected && attempt < 5)
            {
                await Task.Delay(100 * attempt);
            }
        }
    }

    // The rows a migration seeds, which Respawn emptied with the rest: the Warehouse, and the VAT and No Tax schemes.
    private static async Task ReseedAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO locations (id, name, is_active, is_default) VALUES (1, 'Warehouse', true, true) ON CONFLICT (id) DO NOTHING;
            INSERT INTO taxing_schemes (id, name, tax_name, rate, is_active) VALUES (1, 'VAT', 'VAT', 12, true), (2, 'No Tax', 'Tax', 0, true) ON CONFLICT (id) DO NOTHING;
            """,
            connection);
        await command.ExecuteNonQueryAsync();
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
