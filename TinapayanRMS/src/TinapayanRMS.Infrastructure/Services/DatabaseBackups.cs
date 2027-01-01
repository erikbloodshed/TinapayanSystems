using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Infrastructure.Upgrades;

namespace TinapayanRMS.Infrastructure.Services;

/// <summary>
/// <see cref="IAppDatabases"/> over PostgreSQL's own tools (PostgresBackups): TinapayanRMS's backups, and, as it can keep
/// several databases, starting over and the server's other databases that hold its data.
/// </summary>
/// <param name="folder">Where the backups go: <see cref="DefaultFolder"/>, or a test's own folder.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="toolTimeout">How long pg_dump or pg_restore may run before it's stopped; half an hour unless a test says otherwise.</param>
/// <param name="takenRecord">Where the backups the app takes are recorded for this Windows user (TakenBackups), or nowhere.</param>
public sealed class DatabaseBackups(
    IDbContextFactory<TinapayanRMSDbContext> dbContextFactory,
    string folder,
    string? toolsFolder = null,
    TimeSpan? toolTimeout = null,
    IViewStateStore? takenRecord = null)
    : PostgresBackups<TinapayanRMSDbContext>(dbContextFactory, App, folder, toolsFolder, toolTimeout, takenRecord), IAppDatabases
{
    /// <summary>
    /// %ProgramData%\TinapayanRMS\Backups: one folder on the computer, as the database is one, kept for the Windows user
    /// using the app (BackupFolder).
    /// </summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanRMS", "Backups");

    /// <summary>What the shared backups and updates need to know of TinapayanRMS's database. Its locks' keys are its own.</summary>
    public static AppDatabase<TinapayanRMSDbContext> App { get; } = new()
    {
        Open = connectionString => new TinapayanRMSDbContext(TinapayanRMSDbContext.CreateOptions(connectionString)),
        Words = BackupTexts.Words,
        SwapLockKey = 0x54524D53,
        ProvingLockKey = 0x54524D50,
        ProofCopyPrefix = "tinapayanrms-proof-",
        Counted =
        [
            new CountedTable("raw materials", "raw_materials"),
            new CountedTable("sub-recipes", "sub_recipes", EarlierName: "sub_assemblies"),
            new CountedTable("products", "products"),
        ],
        Oldest = new OldestUpdatable(DataUpgrades.OldestUpdatable, BackupTexts.TooOldText, BackupTexts.DatabaseTooOldText),
        OverdueChanges = async (dbContext, applied, isBackup, cancellationToken) =>
            (await DataUpgrades.OverdueAsync(
                dbContext, applied, isBackup ? BackupTexts.TooOldText : BackupTexts.DatabaseTooOldText, cancellationToken)).Count,
    };

    /// <summary>How long pg_dump or pg_restore may run before it's stopped, for a test to lengthen once a run it meant to time out has.</summary>
    internal new TimeSpan ToolTimeout
    {
        get => base.ToolTimeout;
        set => base.ToolTimeout = value;
    }

    /// <summary>
    /// Reset Database: a restore with no backup to restore. After the safety backup, a section made empty beside the app's and
    /// given every migration, with what a new database starts with (the seeded roles), is swapped in as a restored one is
    /// (SwapInAsync): until then the data is as it was, and one cut short changes nothing.
    /// </summary>
    public async Task<DatabaseBackup> StartOverAsync(CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        return await InTurnAsync(async () =>
        {
            var safety = await BackUpInTurnAsync(target, BackupKind.BeforeStartOver, DateTime.Now, cancellationToken);
            await using var turn = await TakeRestoringAsync(target, cancellationToken);
            var isEmpty = false;
            try
            {
                await DropRestoringSectionAsync(target, cancellationToken);
                await using (var dbContext = App.Open(target.WithSection(target.Section + RestoringSuffix).Connection.ConnectionString))
                {
                    await dbContext.Database.MigrateAsync(cancellationToken);
                }

                await SwapInAsync(target, cancellationToken);
                isEmpty = true;
                return safety;
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
                await ClearUpAsync(isEmpty, () => DropRestoringSectionAsync(target, CancellationToken.None));
            }
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListAppDatabasesAsync(CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        string[] known;
        await using (var dbContext = App.Open(target.Connection.ConnectionString))
        {
            known = [.. dbContext.Database.GetMigrations()];
        }

        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        var names = new List<string>();
        await using (var command = new NpgsqlCommand(
            """
            SELECT datname
            FROM pg_database
            WHERE datallowconn AND NOT datistemplate AND datname <> @maintenance AND has_database_privilege(datname, 'CONNECT')
            ORDER BY datname
            """,
            connection))
        {
            command.Parameters.AddWithValue("maintenance", MaintenanceDatabase);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                names.Add(reader.GetString(0));
            }
        }

        // Each asked on a connection of its own, a few at a time: one after another, a server holding many databases (a
        // developer's, with every test database) kept the list waiting seconds.
        var isApp = new bool[names.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, names.Count),
            new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken },
            async (i, token) => isApp[i] = !DatabaseNameRules.IsScratch(names[i]) && await IsAppDatabaseAsync(target.WithDatabase(names[i]), known, token));
        return [.. names.Where((_, i) => isApp[i])];
    }

    // Apart from the list, which asks every database on the server: a size is of the app's section, as another app may share
    // the database, so each is asked in the database itself, and only of the app's.
    public async Task<IReadOnlyList<AppDatabase>> SizeAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        var sizes = new long?[names.Count];
        await Parallel.ForEachAsync(
            names.Index(),
            new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken },
            async (named, token) => sizes[named.Index] = await SizeOfAsync(target.WithDatabase(named.Item), token));
        return [.. names.Zip(sizes)
            .Where(sized => sized.Second is not null)
            .Select(sized => new AppDatabase(sized.First, sized.Second!.Value))
            .OrderBy(database => database.Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// How much the app's tables take in <paramref name="database"/>, with their indexes: its section's, or the earlier
    /// place's in a database this version hasn't opened yet. Null for one dropped or closed since it was found.
    /// </summary>
    private static async Task<long?> SizeOfAsync(Target database, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(database.Connection.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                SELECT coalesce(sum(pg_total_relation_size(pg_class.oid)), 0)::bigint
                FROM pg_class
                JOIN pg_namespace ON pg_namespace.oid = pg_class.relnamespace
                WHERE relkind IN ('r', 'm') AND nspname = ANY(@sections)
                """,
                connection);
            command.Parameters.AddWithValue("sections", new[] { database.Section, DatabaseSections.Earlier });
            return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
        }
        catch (Exception ex) when (IsGoneOrNotOurs(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// Whether <paramref name="database"/> records any of the app's updates: the app's data, whatever version. Another app's
    /// database records its own; one this account can't read isn't listed. Whether there's a record this
    /// account may read is asked first (<see cref="ReadableHistorySql"/>): read blind, every other app's database the list
    /// came to put an error in the server's log, "relation does not exist" or "permission denied", each time it was shown.
    /// </summary>
    private static async Task<bool> IsAppDatabaseAsync(Target database, string[] known, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(database.Connection.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            foreach (var section in (string[])[database.Section, DatabaseSections.Earlier])
            {
                var updates = $"{Quote(section)}.\"__EFMigrationsHistory\"";
                await using (var readable = new NpgsqlCommand(ReadableHistorySql, connection))
                {
                    readable.Parameters.AddWithValue("section", section);
                    if (!(bool)(await readable.ExecuteScalarAsync(cancellationToken))!)
                    {
                        continue;
                    }
                }

                await using var command = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {updates} WHERE migration_id = ANY(@known))", connection);
                command.Parameters.AddWithValue("known", known);
                if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!)
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception ex) when (IsGoneOrNotOurs(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Whether asking a database failed because it isn't the app's, isn't this account's to read, was dropped since it was
    /// found or is closed to connections, or is being dropped as it was read: a drop ends this account's connections to it
    /// first (pg_terminate_backend, as DropDatabaseAsync does), which reaches this one as 57P01. A server shutting down
    /// says 57P01 too, but then the next database's connection fails, and the list with it. The same connection ended can
    /// also be met while Npgsql was still writing the query rather than reading the 57P01 the server sent before closing
    /// it: "Exception while writing to stream" (CI's Windows runner, 2026-12-05).
    /// </summary>
    private static bool IsGoneOrNotOurs(Exception ex) => ex switch
    {
        PostgresException postgres => postgres.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InsufficientPrivilege
            or PostgresErrorCodes.InvalidCatalogName or PostgresErrorCodes.ObjectNotInPrerequisiteState
            or PostgresErrorCodes.AdminShutdown,
        NpgsqlException npgsql => npgsql.InnerException is IOException,
        _ => false,
    };

    /// <summary>
    /// Whether a section has an EF Core migration history this account may read, asked of the catalogue so that neither
    /// answer is an error, nor is a schema closed to it, as the public one of the database the business's apps share is.
    /// </summary>
    private const string ReadableHistorySql = """
        SELECT EXISTS (
            SELECT 1
            FROM pg_class
            JOIN pg_namespace ON pg_namespace.oid = pg_class.relnamespace
            WHERE nspname = @section AND relname = '__EFMigrationsHistory'
                AND has_schema_privilege(pg_namespace.oid, 'USAGE') AND has_table_privilege(pg_class.oid, 'SELECT'))
        """;

    /// <summary>
    /// A new database named <paramref name="name"/>, given every update of the app, as Reset Database's empty one is; refused
    /// when one has that name already. One that fails part-way is dropped again.
    /// </summary>
    public async Task CreateEmptyAsync(string name, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        var made = target.WithDatabase(name);
        await CreateNewAsync(target, name, cancellationToken);
        try
        {
            await using var dbContext = App.Open(made.Connection.ConnectionString);
            await dbContext.Database.MigrateAsync(cancellationToken);
        }
        catch
        {
            await DropDatabaseAsync(target, name, CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// A new database named <paramref name="name"/> holding <paramref name="backup"/>: restored into a scratch database
    /// first, checked and brought up to date as a restore's is, then given the name. The database the app has open is never
    /// touched, and nothing is left of one that fails part-way.
    /// </summary>
    public async Task CreateFromBackupAsync(DatabaseBackup backup, string name, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await InTurnAsync(async () =>
        {
            await ReadHeaderAsync(target, backup.Path, cancellationToken);
            await RefuseTakenNameAsync(target, name, cancellationToken);
            var scratch = target.WithDatabase(name).ScratchDatabase(RestoringSuffix);
            try
            {
                await RestoreIntoAsync(target, scratch, backup, cancellationToken);
                await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
                await DisconnectEveryoneAsync(connection, scratch.Database, cancellationToken);
                await ExecuteNamingAsync(connection, $"ALTER DATABASE {Quote(scratch.Database)} RENAME TO {Quote(name)}", name, cancellationToken);
            }
            finally
            {
                await DropDatabaseAsync(target, scratch.Database, CancellationToken.None);
            }
            return true;
        }, cancellationToken);
    }

    /// <summary>Creates <paramref name="name"/> empty; refused, as one that's taken, when it's there already.</summary>
    private static async Task CreateNewAsync(Target target, string name, CancellationToken cancellationToken)
    {
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await ExecuteNamingAsync(connection, $"CREATE DATABASE {Quote(name)} TEMPLATE template0 ENCODING 'UTF8'", name, cancellationToken);
    }

    /// <summary>A statement that gives a database <paramref name="name"/>, refused in the staff's words when one has it already.</summary>
    private static async Task ExecuteNamingAsync(NpgsqlConnection connection, string sql, string name, CancellationToken cancellationToken)
    {
        try
        {
            await ExecuteAsync(connection, sql, cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
            throw new BusinessRuleException(NameTakenText(name), ex);
        }
    }

    private static async Task RefuseTakenNameAsync(Target target, string name, CancellationToken cancellationToken)
    {
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", connection);
        command.Parameters.AddWithValue("name", name);
        if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!)
        {
            throw new BusinessRuleException(NameTakenText(name));
        }
    }

    private static string NameTakenText(string name) => $"There is a database named {name} already: choose another name, or open that one.";
}
