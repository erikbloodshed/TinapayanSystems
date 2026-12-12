using Microsoft.EntityFrameworkCore;
using Npgsql;
using TinapayanRMS.Infrastructure;

namespace TinapayanRMS.Tests.Common.Fixtures;

/// <summary>
/// A database of a test's own, on the same server as its project's test database, migrated and dropped again when the
/// test is done: for a test that backs up and restores a whole database, which mustn't be the shared one Respawn resets
/// for every other test (a restore puts everyone out of it), nor the developer's.
/// </summary>
public sealed class ThrowawayDatabase : IAsyncDisposable
{
    private readonly string _maintenanceConnectionString;

    private ThrowawayDatabase(string connectionString, string maintenanceConnectionString)
    {
        ConnectionString = connectionString;
        _maintenanceConnectionString = maintenanceConnectionString;
    }

    public string ConnectionString { get; }

    public string Name => new NpgsqlConnectionStringBuilder(ConnectionString).Database!;

    /// <summary>A new, migrated database named tinapayanrms_test_backup_ and eight characters of a GUID, or <paramref name="name"/>.</summary>
    /// <param name="like">A connection string to the server to make it on, such as the fixture's.</param>
    /// <param name="name">
    /// Its name, for a database whose name says whose it is (the benchmarks' tinapayanrms_bench_ copies, which their
    /// script drops by name when a run was killed); it mustn't be there already.
    /// </param>
    public static async Task<ThrowawayDatabase> CreateAsync(string like, CancellationToken cancellationToken, string? name = null)
    {
        var database = Of(like, name ?? $"tinapayanrms_test_backup_{Guid.NewGuid():N}"[..33]);
        await using var dbContext = database.CreateDbContext();
        await dbContext.Database.MigrateAsync(cancellationToken);
        return database;
    }

    /// <summary>
    /// A name for a database the app's lists show, tinapayanrms_listed_ and eight characters of a GUID: Settings → Databases
    /// leaves out the tests' tinapayanrms_test_ ones, and won't make a new one under such a name (DatabaseNameRules.IsTests),
    /// so a test of that screen opens one of these, and the databases it makes are named after it.
    /// </summary>
    public static string ListedName() => $"tinapayanrms_listed_{Guid.NewGuid():N}"[..28];

    /// <summary>
    /// The database <paramref name="name"/> on <paramref name="like"/>'s server, made or not: to reach one a run made before,
    /// and to drop it (<see cref="DisposeAsync"/>).
    /// </summary>
    public static ThrowawayDatabase Of(string like, string name)
    {
        var builder = new NpgsqlConnectionStringBuilder(like) { Database = name };
        // Dropping a database checkpoints first on Windows, which after a busy test run can outlast the default 30 seconds.
        var maintenance = new NpgsqlConnectionStringBuilder(like) { Database = "postgres", Pooling = false, CommandTimeout = 600 };
        return new ThrowawayDatabase(builder.ConnectionString, maintenance.ConnectionString);
    }

    /// <summary>
    /// Puts the app's tables back where they were before it had a section of its database (DatabaseSections): the schema
    /// every PostgreSQL database has, open to everyone as that one is.
    /// </summary>
    public async Task MoveOutOfItsSectionAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            $"DROP SCHEMA public; ALTER SCHEMA {TinapayanRMSDbContext.Section} RENAME TO public; GRANT USAGE ON SCHEMA public TO PUBLIC", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public TinapayanRMSDbContext CreateDbContext() => new(TinapayanRMSDbContext.CreateOptions(ConnectionString));

    public IDbContextFactory<TinapayanRMSDbContext> CreateDbContextFactory() => new Factory(this);

    /// <summary>
    /// Ends this account's connections to the database, then drops it. Not WITH (FORCE), which also tries to end an
    /// autovacuum worker in it, and an account that isn't a superuser may not.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_maintenanceConnectionString);
        await connection.OpenAsync();
        for (var attempt = 0; attempt < 100; attempt++)
        {
            await using var disconnect = new NpgsqlCommand(
                "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity "
                + "WHERE datname = @name AND pid <> pg_backend_pid() AND backend_type = 'client backend' AND usename = current_user",
                connection);
            disconnect.Parameters.AddWithValue("name", Name);
            if ((long)(await disconnect.ExecuteScalarAsync())! == 0)
            {
                break;
            }

            await Task.Delay(100);
        }

        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\"", connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class Factory(ThrowawayDatabase database) : IDbContextFactory<TinapayanRMSDbContext>
    {
        public TinapayanRMSDbContext CreateDbContext() => database.CreateDbContext();
    }
}
