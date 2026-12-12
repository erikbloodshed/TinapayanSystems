using Microsoft.EntityFrameworkCore;
using Npgsql;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;

namespace TinapayanBMS.Infrastructure.Services;

/// <summary>
/// The database's backups, as PostgreSQL's own: pg_dump writes the
/// whole database to a file in <see cref="Folder"/> in its custom format, and pg_restore reads one back. A restore goes into
/// a scratch database first, which is checked and brought up to date before it takes the database's place, so a backup
/// that's refused or fails part-way never touches the data. Every statement runs on its own unpooled connection to the
/// server's maintenance database (postgres), never the app's pooled ones. TinapayanRMS's, with TinapayanBMS's tables
/// counted in a proof, and no data upgrades: TinapayanBMS's updates are its migrations alone.
/// </summary>
/// <param name="folder">Where the backups go: <see cref="DefaultFolder"/>, or a test's own folder.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="toolTimeout">How long pg_dump or pg_restore may run before it's stopped; half an hour unless a test says otherwise.</param>
/// <param name="takenRecord">
/// Where the backups the app takes are recorded for this Windows user (TakenBackups): the app's view state. With one, the
/// weekly proof only restores a backup recorded there, as it was written. Null in a host that keeps none (the tests of
/// other things), where every backup in the folder counts as taken.
/// </param>
public sealed class DatabaseBackups(
    IDbContextFactory<TinapayanBMSDbContext> dbContextFactory,
    string folder,
    string? toolsFolder = null,
    TimeSpan? toolTimeout = null,
    IViewStateStore? takenRecord = null)
    : IDatabaseBackups, IDisposable
{
    private readonly TakenBackups? _taken = takenRecord is null ? null : new TakenBackups(takenRecord, folder);

    /// <summary>
    /// %ProgramData%\TinapayanBMS\Backups: one folder on the computer, as the database is one, kept for the Windows user
    /// using the app (BackupFolder).
    /// </summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanBMS", "Backups");

    /// <summary>The maintenance database every PostgreSQL server has, which the statements that create, rename and drop a database run in.</summary>
    private const string MaintenanceDatabase = "postgres";

    /// <summary>What a restore renames the database to while the restored copy takes its name, before it's dropped.</summary>
    public const string ReplacedSuffix = "_replaced";

    /// <summary>How long a restore waits for the database's other connections to close once they've been told to.</summary>
    private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Ten minutes for a statement on the maintenance database. On Windows, PostgreSQL checkpoints before it drops a
    /// database, syncing every file it has written since the last one: after a busy spell that has taken 30 seconds on the
    /// development PC, Npgsql's default timeout.
    /// </summary>
    private const int MaintenanceCommandTimeoutSeconds = 600;

    /// <summary>
    /// How old a partial file must be before it's taken for one left behind (a computer turned off mid-way) and deleted.
    /// Far longer than a tool may run, so it's never one a backup in another copy of the app is still writing.
    /// </summary>
    private static readonly TimeSpan PartialAbandonedAfter = TimeSpan.FromDays(1);

    private readonly PostgresTools _tools = new(toolsFolder, toolTimeout);

    /// <summary>
    /// The day's automatic backup starts in the background at startup, while Settings may already be taking one or
    /// restoring, so backups and restores take turns. So do copies out (<see cref="CopyToAsync"/>): the day's backup is
    /// copied to the second folder from the background while Settings may be copying one there, and two copies to one
    /// file at once fought over its partial file, the loser saying the copy hadn't gone through though the other's had. A
    /// copy in needs no turn: its name says it was copied in (BackupKind.CopiedIn), so nothing else writes that file.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    public string Folder => folder;

    public IReadOnlyList<DatabaseBackup> List()
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. new DirectoryInfo(folder).EnumerateFiles("*" + BackupRules.Extension).Select(Describe).OrderByDescending(b => b.TakenAt)]
                : [];
        }
        catch (UnauthorizedAccessException ex) when (OperatingSystem.IsWindows())
        {
            // Closed to this Windows user, as another's is.
            throw new BusinessRuleException(BackupFolder.AnotherUsersText(folder), ex);
        }
    }

    public async Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) =>
        BackupRules.Newest(List(), (await TargetAsync(cancellationToken)).Database, DateTime.Now);

    public async Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken)
    {
        var database = (await TargetAsync(cancellationToken)).Database;
        var taken = _taken is null ? List() : [.. List().Where(backup => _taken.Has(Path.GetFileName(backup.Path)))];
        return BackupRules.Newest(taken, database, DateTime.Now);
    }

    public async Task<DatabaseBackup> BackUpAsync(BackupKind kind, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await _turn.WaitAsync(cancellationToken);
        try
        {
            return await BackUpInTurnAsync(target, kind, DateTime.Now, cancellationToken);
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await _turn.WaitAsync(cancellationToken);
        try
        {
            EnsureFolder();
            return BackupRules.IsDailyBackupDue(List(), target.Database, now)
                ? await BackUpInTurnAsync(target, BackupKind.Automatic, now, cancellationToken)
                : null;
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        EnsureFolder();
        var path = FreePath(target.Database, BackupKind.CopiedIn, DateTime.Now);
        await CopyAsync(sourcePath, path, cancellationToken);
        return Describe(new FileInfo(path));
    }

    public async Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken)
    {
        // Onto itself: opening it to write would empty it before it was read.
        if (string.Equals(Path.GetFullPath(destinationPath), Path.GetFullPath(backup.Path), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            await CopyAsync(backup.Path, destinationPath, cancellationToken);
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken) =>
        await ReadHeaderAsync(await TargetAsync(cancellationToken), backup.Path, cancellationToken);

    public async Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await _turn.WaitAsync(cancellationToken);
        try
        {
            // A file that isn't a backup is refused before the safety backup is even taken.
            await ReadHeaderAsync(target, backup.Path, cancellationToken);
            var safety = await BackUpInTurnAsync(target, BackupKind.BeforeRestore, DateTime.Now, cancellationToken);
            var scratch = target.WithDatabase(target.Database + "_restoring");
            try
            {
                await CreateDatabaseAsync(target, scratch.Database, cancellationToken);
                await RestoreFileAsync(scratch, backup.Path, cancellationToken);
                var updatesApplied = await BringUpToDateAsync(scratch, cancellationToken);
                await SwapInAsync(target, scratch.Database, cancellationToken);
                return new RestoredBackup(safety, updatesApplied);
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
                await DropDatabaseAsync(target, scratch.Database, CancellationToken.None);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Delete(DatabaseBackup backup) => File.Delete(backup.Path);

    /// <summary>
    /// Restores <paramref name="backup"/> into a scratch database (<see cref="ProvingSuffix"/>), all or nothing as a restore
    /// does, counts what it holds and drops it. It needs no turn: it reads a finished file and never touches the database.
    /// Two copies of the app on one server take turns by an advisory lock held on the maintenance connection meanwhile, as
    /// they'd otherwise drop each other's scratch database part-way. One cut short (the app ended) leaves the scratch
    /// database to the next proof, which drops it first. With a record of the backups taken (TakenBackups), only a file
    /// the app took for this Windows user is restored, and from a private copy checked against it
    /// (<see cref="PrivateCopyAsTakenAsync"/>).
    /// </summary>
    public async Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        var copy = _taken is null ? null : await PrivateCopyAsTakenAsync(backup, cancellationToken);
        try
        {
            var path = copy ?? backup.Path;
            await ReadHeaderAsync(target, path, cancellationToken);
            var scratch = target.WithDatabase(target.Database + ProvingSuffix);
            await using var turn = await OpenMaintenanceAsync(target, cancellationToken);
            await using (var take = new NpgsqlCommand("SELECT pg_advisory_lock(@key, hashtext(@name))", turn))
            {
                take.Parameters.AddWithValue("key", ProvingLockKey);
                take.Parameters.AddWithValue("name", scratch.Database);
                await take.ExecuteNonQueryAsync(cancellationToken);
            }

            try
            {
                await CreateDatabaseAsync(target, scratch.Database, cancellationToken);
                await RestoreFileAsync(scratch, path, cancellationToken);
                return await CountAsync(scratch, backup, cancellationToken);
            }
            finally
            {
                // The lock goes with the maintenance connection, as it closes.
                await DropDatabaseAsync(target, scratch.Database, CancellationToken.None);
            }
        }
        finally
        {
            if (copy is not null)
            {
                DeleteIfPossible(copy);
            }
        }
    }

    /// <summary>
    /// A copy of <paramref name="backup"/> in the Windows user's own temporary folder, which no other user can write to,
    /// once it's found to hold what the app wrote when it took it (TakenBackups); a BusinessRuleException when it doesn't, or
    /// the app has no record of taking it. The proof restores the copy, so the file in the shared folder can't be swapped
    /// between the check and the restore.
    /// </summary>
    private async Task<string> PrivateCopyAsTakenAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        DeleteAbandonedProofCopies();
        var copy = Path.Combine(Path.GetTempPath(), $"{ProofCopyPrefix}{Guid.NewGuid():N}{BackupRules.Extension}");
        try
        {
            await using (var source = new FileStream(backup.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var destination = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken);
            }

            return _taken!.IsAsTaken(Path.GetFileName(backup.Path), copy) ? copy : throw new BusinessRuleException(BackupRules.NotAsTakenText);
        }
        catch
        {
            DeleteIfPossible(copy);
            throw;
        }
    }

    /// <summary>What a proof's private copy of a backup is named, before a part of its own.</summary>
    internal const string ProofCopyPrefix = "tinapayanbms-proof-";

    /// <summary>The copies a proof cut short (the app ended, a power cut) left in the temporary folder: each holds the whole database.</summary>
    private static void DeleteAbandonedProofCopies()
    {
        foreach (var file in new DirectoryInfo(Path.GetTempPath()).EnumerateFiles(ProofCopyPrefix + "*" + BackupRules.Extension))
        {
            if (DateTime.UtcNow - file.CreationTimeUtc > PartialAbandonedAfter)
            {
                DeleteIfPossible(file.FullName);
            }
        }
    }

    /// <summary>What a proof's scratch database is named after the database: "tinapayanbms_proving".</summary>
    public const string ProvingSuffix = "_proving";

    /// <summary>
    /// The advisory lock's first key a proof takes, with the scratch database's name as its second ("TBMP", TinapayanRMS's
    /// "TRMP" for TinapayanBMS, so the two apps' proofs on one server never wait on each other).
    /// </summary>
    private const int ProvingLockKey = 0x54424D50;

    /// <summary>
    /// The restored copy's record of the app's updates, and its component groups, packs, saved plans and the mixes in its
    /// copy of TinapayanRMS's recipes. A copy with no such record isn't the app's data, whatever else it holds.
    /// </summary>
    private static async Task<BackupProof> CountAsync(Target scratch, DatabaseBackup backup, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(scratch.Connection.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT (SELECT count(*) FROM "__EFMigrationsHistory"),
                   (SELECT count(*) FROM component_groups),
                   (SELECT count(*) FROM packs),
                   (SELECT count(*) FROM saved_plans),
                   (SELECT count(*) FROM recipe_mixes)
            """,
            connection);
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            var updates = reader.GetInt64(0);
            return updates == 0
                ? throw new BusinessRuleException(BackupRules.ProvedNotThisAppsText)
                : new BackupProof(backup, (int)updates, reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetInt64(4));
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            throw new BusinessRuleException(BackupRules.ProvedNotThisAppsText, ex);
        }
    }

    /// <summary>
    /// <see cref="SwapInAsync"/> closes the database to connections and waits for everyone to leave it (up to
    /// <see cref="DisconnectTimeout"/>), then renames it aside (<see cref="ReplacedSuffix"/>) before it renames the restored
    /// copy in its place. Cut short (the app ended, a power cut) after it closed the database and before it renamed it, the
    /// database is left closed and nothing can open it; cut short between the two renames, nothing has the database's
    /// name. Either way every screen fails to load. This opens the closed database again, or renames the one set aside back
    /// and opens it, as it was before the restore began; the restored copy is left to the next restore, which drops it
    /// first. Nothing is done when the database is there and open, or gone with none set aside. While another copy of the
    /// app holds the swap's lock (<see cref="SwapLockKey"/>), it's swapping the database now and closed it on purpose, so
    /// this waits for it to finish: told there was nothing to put back, the app would find no database between the two
    /// renames and make an empty one in its place.
    /// </summary>
    public async Task<bool> RecoverInterruptedRestoreAsync(CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        var replaced = target.Database + ReplacedSuffix;
        await _turn.WaitAsync(cancellationToken);
        try
        {
            // Held until the connection closes, as this returns: a swap another copy starts meanwhile waits for it.
            await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
            await TakeSwapLockAsync(connection, target.Database, cancellationToken);
            await using var command = new NpgsqlCommand("SELECT datname, datallowconn FROM pg_database WHERE datname = ANY(@names)", connection);
            command.Parameters.AddWithValue("names", new[] { target.Database, replaced });
            var present = new Dictionary<string, bool>(StringComparer.Ordinal);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    present[reader.GetString(0)] = reader.GetBoolean(1);
                }
            }

            if (present.TryGetValue(target.Database, out var allowsConnections))
            {
                if (allowsConnections)
                {
                    return false;
                }

                await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS true", cancellationToken);
                return true;
            }

            if (!present.ContainsKey(replaced))
            {
                return false;
            }

            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(replaced)} RENAME TO {Quote(target.Database)}", cancellationToken);
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS true", cancellationToken);
            return true;
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();

    /// <summary>
    /// Where a new backup goes: a name no file in the folder has yet, whole or still being written
    /// (BackupRules.FreeFileNameFor), so it overwrites none.
    /// </summary>
    private string FreePath(string databaseName, BackupKind kind, DateTime takenAt) =>
        Path.Combine(folder, BackupRules.FreeFileNameFor(databaseName, kind, takenAt, name =>
            File.Exists(Path.Combine(folder, name)) || File.Exists(Path.Combine(folder, name + BackupRules.PartialSuffix))));

    /// <summary>Creates the folder if it's missing, and keeps it for the Windows user running the app (BackupFolder).</summary>
    public void EnsureFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            BackupFolder.Ensure(folder);
        }
        else
        {
            Directory.CreateDirectory(folder);
        }
    }

    /// <summary>A file in the folder, by its name when the app named it, else as copied in, dated by when it was written.</summary>
    private static DatabaseBackup Describe(FileInfo file) =>
        BackupRules.TryParse(file.Name, out var databaseName, out var kind, out var takenAt)
            ? new(file.FullName, databaseName, kind, takenAt, file.Length)
            : new(file.FullName, null, BackupKind.CopiedIn, file.LastWriteTime, file.Length);

    /// <summary>
    /// pg_dump writes to a partial file, which only takes the backup's name once pg_dump has finished without an error.
    /// So whatever stops it part-way (a power cut, the process killed) leaves nothing that reads as a backup. pg_dump makes
    /// its file before it even connects, and under the backup's own name a stray one would count as the day's backup, so
    /// none would be taken that day.
    /// </summary>
    private async Task<DatabaseBackup> BackUpInTurnAsync(Target target, BackupKind kind, DateTime takenAt, CancellationToken cancellationToken)
    {
        EnsureFolder();
        var path = FreePath(target.Database, kind, takenAt);
        var partial = path + BackupRules.PartialSuffix;
        try
        {
            await _tools.RunAsync("pg_dump", target.Connection, ["--format=custom", "--file", partial, "--dbname", target.Database], cancellationToken);
            File.Move(partial, path);
        }
        catch
        {
            DeleteIfPossible(partial);
            throw;
        }

        RecordTaken(path);
        DeleteAbandonedPartials();
        if (kind == BackupKind.Automatic)
        {
            DeleteOldAutomaticBackups(target.Database);
        }

        return Describe(new FileInfo(path));
    }

    /// <summary>
    /// Records the backup just written as one the app took (TakenBackups). One that can't be read back now (a virus scanner
    /// has it open) isn't recorded, so the weekly proof passes over it: the backup itself was taken all the same.
    /// </summary>
    private void RecordTaken(string path)
    {
        try
        {
            _taken?.Record(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next backup is recorded, and proved in its place.
        }
    }

    /// <summary>
    /// The automatic backups beyond the ones kept. One that can't be deleted now (open in another program) is left for the
    /// next day's backup to try again: the backup just taken is what matters.
    /// </summary>
    private void DeleteOldAutomaticBackups(string databaseName)
    {
        foreach (var old in BackupRules.AutomaticToDelete(List(), databaseName, DateTime.Now))
        {
            DeleteIfPossible(old.Path);
        }
    }

    /// <summary>Partial files a run that never finished left behind: nothing will ever make them whole.</summary>
    private void DeleteAbandonedPartials()
    {
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*" + BackupRules.PartialSuffix))
        {
            if (DateTime.UtcNow - file.LastWriteTimeUtc > PartialAbandonedAfter)
            {
                DeleteIfPossible(file.FullName);
            }
        }
    }

    /// <summary>Deletes a file that's in the way but isn't what matters: one that can't be deleted now is tried again later, and hides no other failure.</summary>
    private static void DeleteIfPossible(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Open in another program, or a tool that's stopped but hasn't let go of it yet.
        }
    }

    /// <summary>
    /// What the file says of itself, as pg_restore lists it. A file pg_restore can't read is refused as no backup, and one
    /// from a newer PostgreSQL than this computer's as that.
    /// </summary>
    private async Task<BackupHeader> ReadHeaderAsync(Target target, string path, CancellationToken cancellationToken)
    {
        string listing;
        try
        {
            listing = await _tools.RunAsync("pg_restore", target.Connection, ["--list", path], cancellationToken);
        }
        catch (PostgresToolException ex) when (ex.Error.Contains("unsupported version", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(BackupRules.NewerPostgresText, ex);
        }
        catch (PostgresToolException ex)
        {
            throw new BusinessRuleException(BackupRules.NotADatabaseBackupText, ex);
        }

        return BackupRules.TryReadArchiveListing(listing, out var header)
            ? header
            : throw new BusinessRuleException(BackupRules.NotADatabaseBackupText);
    }

    /// <summary>
    /// Restores <paramref name="path"/> into the empty scratch database, all or nothing. The objects are made the restoring
    /// account's own, whoever owned them where the backup was taken, as on another computer.
    /// </summary>
    private async Task RestoreFileAsync(Target scratch, string path, CancellationToken cancellationToken) =>
        await _tools.RunAsync(
            "pg_restore",
            scratch.Connection,
            ["--no-owner", "--no-privileges", "--exit-on-error", "--single-transaction", "--dbname", scratch.Database, path],
            cancellationToken);

    /// <summary>
    /// Brings the restored backup up to this version of the app: the updates it lacks are
    /// applied, so the app works with it straight away. One from a later version, or of another app's database, is refused
    /// (BackupRules.UpdatesNeeded) before it takes the database's place.
    /// </summary>
    private static async Task<int> BringUpToDateAsync(Target scratch, CancellationToken cancellationToken)
    {
        await using var dbContext = new TinapayanBMSDbContext(TinapayanBMSDbContext.CreateOptions(scratch.Connection.ConnectionString));
        var applied = (await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        var updates = BackupRules.UpdatesNeeded(applied, [.. dbContext.Database.GetMigrations()]).Count;
        if (updates > 0)
        {
            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        return updates;
    }

    /// <summary>
    /// Puts the restored scratch database in the database's place by renaming the two, and drops the one it replaced.
    /// Everyone is put out of the database first (the app's own pooled connections included, which the app reloads after
    /// anyway) and kept out while the names change. If either rename fails, the database gets its name back and is opened
    /// to everyone again, as it was. The swap's lock (<see cref="SwapLockKey"/>) is held throughout, on the connection the
    /// statements run on, so the server lets it go however this ends: while it's held, another copy of the app starting
    /// doesn't take the closed database for one a swap cut short left closed (<see cref="RecoverInterruptedRestoreAsync"/>).
    /// </summary>
    private static async Task SwapInAsync(Target target, string scratchDatabase, CancellationToken cancellationToken)
    {
        var replaced = target.Database + ReplacedSuffix;
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await TakeSwapLockAsync(connection, target.Database, cancellationToken);
        await DropDatabaseAsync(target, replaced, cancellationToken);
        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS false", cancellationToken);
        try
        {
            await DisconnectEveryoneAsync(connection, target.Database, cancellationToken);
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} RENAME TO {Quote(replaced)}", cancellationToken);
        }
        catch
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS true", CancellationToken.None);
            throw;
        }

        try
        {
            await DisconnectEveryoneAsync(connection, scratchDatabase, cancellationToken);
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(scratchDatabase)} RENAME TO {Quote(target.Database)}", cancellationToken);
        }
        catch
        {
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(replaced)} RENAME TO {Quote(target.Database)}", CancellationToken.None);
            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS true", CancellationToken.None);
            throw;
        }

        // It's closed to new connections, and everyone was put out of it before the rename.
        await ExecuteAsync(connection, $"DROP DATABASE {Quote(replaced)}", CancellationToken.None);
    }

    /// <summary>
    /// The advisory lock's first key a swap holds, with the database's name as its second ("TBMS"): a session lock, so the
    /// server lets it go when the connection holding it ends, the app ending or the power going included.
    /// </summary>
    public const int SwapLockKey = 0x54424D53;

    /// <summary>Takes the swap's lock on <paramref name="database"/> for <paramref name="connection"/>'s session, waiting for whoever has it.</summary>
    private static async Task TakeSwapLockAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(@key, hashtext(@name))", connection);
        command.Parameters.AddWithValue("key", SwapLockKey);
        command.Parameters.AddWithValue("name", database);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Ends every other connection to <paramref name="database"/> and waits until they've gone: a database can't be renamed
    /// while anyone is in it. Only client connections count: the server's own workers, such as autovacuum, aren't the
    /// app's to end, and the rename stops them itself. A connection another account holds can't be ended from here, and
    /// is waited for.
    /// </summary>
    private static async Task DisconnectEveryoneAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
    {
        var giveUpAt = DateTime.UtcNow + DisconnectTimeout;
        while (true)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user)
                FROM pg_stat_activity
                WHERE datname = @database AND pid <> pg_backend_pid() AND backend_type = 'client backend'
                """,
                connection);
            command.Parameters.AddWithValue("database", database);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                await reader.ReadAsync(cancellationToken);
                if (reader.GetInt64(0) == 0)
                {
                    return;
                }
            }

            if (DateTime.UtcNow > giveUpAt)
            {
                throw new BusinessRuleException("Another program kept using the database, so it couldn't be restored. Close it, then try again.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    private static async Task CreateDatabaseAsync(Target target, string database, CancellationToken cancellationToken)
    {
        await DropDatabaseAsync(target, database, cancellationToken);
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await ExecuteAsync(connection, $"CREATE DATABASE {Quote(database)} TEMPLATE template0 ENCODING 'UTF8'", cancellationToken);
    }

    /// <summary>
    /// Drops <paramref name="database"/> once everyone is out of it. Not WITH (FORCE): that ends the server's own workers
    /// in it too, and an account that isn't a superuser may not end an autovacuum worker, which a database just filled by a
    /// restore often has. A plain DROP DATABASE stops those itself.
    /// </summary>
    private static async Task DropDatabaseAsync(Target target, string database, CancellationToken cancellationToken)
    {
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await DisconnectEveryoneAsync(connection, database, cancellationToken);
        await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {Quote(database)}", cancellationToken);
    }

    /// <summary>
    /// Copies to a partial file beside <paramref name="to"/>, written out to the disk and only then given its name, replacing
    /// a file there. A USB stick pulled out part-way leaves nothing that reads as a backup, and the file it would have
    /// replaced as it was.
    /// </summary>
    private static async Task CopyAsync(string from, string to, CancellationToken cancellationToken)
    {
        var partial = to + BackupRules.PartialSuffix;
        try
        {
            await using (var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var destination = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken);
                destination.Flush(flushToDisk: true);
            }

            File.Move(partial, to, overwrite: true);
        }
        catch
        {
            DeleteIfPossible(partial);
            throw;
        }
    }

    /// <summary>The database the app uses, and how to reach its server, from the app's own connection string.</summary>
    private async Task<Target> TargetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var connection = new NpgsqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        return new Target(connection);
    }

    private static async Task<NpgsqlConnection> OpenMaintenanceAsync(Target target, CancellationToken cancellationToken)
    {
        var settings = new NpgsqlConnectionStringBuilder(target.WithDatabase(MaintenanceDatabase).Connection.ConnectionString)
        {
            CommandTimeout = MaintenanceCommandTimeoutSeconds,
        };
        var connection = new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A database's name as an identifier: a name can't be a parameter where a statement names a database.</summary>
    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>A database and how to reach its server, unpooled: a pooled connection would keep it in use after a statement.</summary>
    private sealed class Target
    {
        public Target(NpgsqlConnectionStringBuilder connection)
        {
            Connection = new NpgsqlConnectionStringBuilder(connection.ConnectionString) { Pooling = false };
        }

        public NpgsqlConnectionStringBuilder Connection { get; }

        public string Database => Connection.Database!;

        public Target WithDatabase(string database) => new(new NpgsqlConnectionStringBuilder(Connection.ConnectionString) { Database = database });
    }
}
