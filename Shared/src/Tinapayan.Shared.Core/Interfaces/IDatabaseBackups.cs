namespace Tinapayan.Shared.Core.Interfaces;

/// <summary>
/// Backups of the app's database, as PostgreSQL's own backup files (pg_dump's custom format) in one folder (Settings →
/// Database, and the day's automatic one at startup). Taking one never changes the database; restoring one
/// replaces everything in it, after a safety backup of what was there.
/// </summary>
public interface IDatabaseBackups
{
    /// <summary>Where the backups are kept.</summary>
    string Folder { get; }

    /// <summary>
    /// Makes <see cref="Folder"/> if it's missing, as taking a backup does, so it can be shown before any backup has made
    /// it: made by the app, only the Windows user using it, SYSTEM and the administrators can open it (BackupFolder).
    /// </summary>
    void EnsureFolder();

    /// <summary>Every backup in <see cref="Folder"/>, newest first; none while the folder doesn't exist yet.</summary>
    IReadOnlyList<DatabaseBackup> List();

    /// <summary>The newest backup in <see cref="Folder"/> taken of this database (BackupRules.Newest); null when it has none.</summary>
    Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The newest backup of this database that the app recorded taking for this Windows user (BackupRules.Newest), the one
    /// the weekly proof restores; null when it has none. A file put in the shared folder by hand is never it.
    /// </summary>
    Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken);

    /// <summary>Backs the database up now, to a new file in <see cref="Folder"/>.</summary>
    Task<DatabaseBackup> BackUpAsync(BackupKind kind, CancellationToken cancellationToken);

    /// <summary>
    /// The day's automatic backup, unless one was taken on <paramref name="now"/>'s day already: null then. The oldest
    /// automatic backups beyond the ones kept are deleted (BackupRules.AutomaticBackupsKept).
    /// </summary>
    Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken);

    /// <summary>
    /// Brings PostgreSQL's statistics of the app's tables up to date (ANALYZE), which its planner picks how to run each query
    /// by: after the day's automatic backup (AutomaticBackups). PostgreSQL does it itself as it counts rows changing, but a
    /// computer turned off without shutting down starts it in crash recovery, which forgets those counts, so a table that
    /// changes slowly could go unanalyzed for good. Only the tables the app's account owns: PostgreSQL would warn in its log of
    /// every other one it may not analyze. A table another statement has locked is passed over, not waited for.
    /// </summary>
    Task AnalyzeAsync(CancellationToken cancellationToken);

    /// <summary>Copies a backup file from elsewhere (a USB stick, another computer) into <see cref="Folder"/>, to restore it from there.</summary>
    Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken);

    /// <summary>
    /// Copies a backup out of <see cref="Folder"/> to <paramref name="destinationPath"/>, replacing a file there, once a
    /// backup, restore or other copy out under way has finished.
    /// </summary>
    Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken);

    /// <summary>What a file holds, read from the file itself; a BusinessRuleException when it isn't a full database backup.</summary>
    Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the database with <paramref name="backup"/>, after a safety backup of it as it is. A backup from an earlier
    /// version of the app is brought up to date afterwards; one from a later version, or of another app's database, is
    /// refused. Whatever goes wrong, the safety backup is put back.
    /// </summary>
    Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken);

    /// <summary>Deletes a backup file: one copied in to restore and then refused or not used.</summary>
    void Delete(DatabaseBackup backup);

    /// <summary>
    /// Proves <paramref name="backup"/> can be restored: restores it into a scratch database of its own, as a restore does
    /// before the swap, counts what it holds, and drops it again. The database itself is never touched. A file that isn't a
    /// backup, one that fails to restore, or one that isn't the app's data throws, as does one the app didn't record taking
    /// for this Windows user or that has changed since (BackupRules.NotAsTakenText): restoring a file runs whatever it holds.
    /// </summary>
    Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the app's data in from <paramref name="from"/>, the database it had to itself before the shop's apps shared one,
    /// into its section of this one, which holds none of it yet: backed up, restored and brought up to date beside the
    /// section, every table's rows counted as it was and as it arrived, and only then put in place. The database it came
    /// from is kept as it was, read-only, so nothing more is saved where the app no longer looks. Whatever goes wrong,
    /// both are as they were.
    /// </summary>
    /// <param name="moving">Told once the data's found, before anything changes.</param>
    /// <returns>What was moved, or null when there's no such database, or the app never used it.</returns>
    Task<MovedData?> MoveInAsync(string from, Action? moving, CancellationToken cancellationToken);

    /// <summary>
    /// Puts the database back under its own name when a restore was cut short as it swapped the restored copy in, between
    /// renaming the database aside and renaming the copy in its place: the app ended there (a power cut, the process
    /// killed), and no database has the app's name. True when it put one back; false, doing nothing, otherwise.
    /// </summary>
    Task<bool> RecoverInterruptedRestoreAsync(CancellationToken cancellationToken);
}

/// <summary>
/// What made a backup: Back Up Now, the day's automatic one, the safety copy a restore takes first, a file brought in to
/// restore, the safety copy an updated app takes before it brings the database up to its version (IDatabaseUpdater), or
/// the one an app that can start over takes before it empties the database.
/// </summary>
public enum BackupKind
{
    Manual,
    Automatic,
    BeforeRestore,
    CopiedIn,
    BeforeUpdate,
    BeforeStartOver,
}

/// <summary>
/// A backup file: where it is, the database it's of (from its name; null for a file the app didn't name), what made it,
/// when, and how big it is.
/// </summary>
public sealed record DatabaseBackup(string Path, string? DatabaseName, BackupKind Kind, DateTime TakenAt, long SizeBytes);

/// <summary>What a backup file says of itself: the database it's of, and when it was taken.</summary>
public sealed record BackupHeader(string DatabaseName, DateTime TakenAt);

/// <summary>
/// A backup restored into a scratch database and found whole: how many of the app's updates it records, and how many it
/// holds of each thing the app counts, deleted ones included.
/// </summary>
public sealed record BackupProof(DatabaseBackup Backup, int Updates, IReadOnlyList<HeldCount> Holds)
{
    /// <summary>What it holds, for the log and the staff: "117 raw materials, 30 sub-recipes and 1,088 products".</summary>
    public string HoldsText
    {
        get
        {
            string[] parts = [.. Holds.Select(held => $"{held.Count:N0} {held.What}")];
            return parts.Length < 2 ? string.Concat(parts) : $"{string.Join(", ", parts[..^1])} and {parts[^1]}";
        }
    }
}

/// <summary>How many of one thing a backup holds: 117 "raw materials".</summary>
public sealed record HeldCount(string What, long Count);

/// <summary>An app's data moved in from the database it had to itself: which, the backup taken of it first, and how many rows arrived.</summary>
public sealed record MovedData(string From, DatabaseBackup Backup, int UpdatesApplied, long Rows);

/// <summary>A restore that went through: the safety backup taken before it, and how many app updates the backup needed.</summary>
public sealed record RestoredBackup(DatabaseBackup SafetyBackup, int UpdatesApplied);
