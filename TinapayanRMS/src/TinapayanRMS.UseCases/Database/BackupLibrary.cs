using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.UseCases.Database;

/// <summary>
/// The backups folder and what's done with it: Settings' Backups page (list, back up now, copy out, restore, restore from a
/// file) and the day's automatic backup (AutomaticBackups). Taking a backup never changes the database; restoring one
/// replaces everything in it, after a safety backup of what was there. A refusal is a <see cref="BusinessRuleException"/>,
/// in words for the business's staff.
/// </summary>
public interface IBackupLibrary
{
    /// <summary>Where the backups are kept.</summary>
    string Folder { get; }

    /// <summary>Makes <see cref="Folder"/> if it's missing, so it can be shown before any backup has made it.</summary>
    void EnsureFolder();

    /// <summary>Every backup in <see cref="Folder"/>, newest first; none while the folder doesn't exist yet.</summary>
    IReadOnlyList<DatabaseBackup> List();

    /// <summary>The newest backup of this database in <see cref="Folder"/>; null when it has none.</summary>
    Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken);

    /// <summary>The newest backup of this database the app took for this Windows user: the one the weekly check proves.</summary>
    Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken);

    /// <summary>Backs the database up now, at the user's ask (Back Up Now), to a new file in <see cref="Folder"/>.</summary>
    Task<DatabaseBackup> BackUpNowAsync(CancellationToken cancellationToken);

    /// <summary>The day's automatic backup, unless one was taken on <paramref name="now"/>'s day already: null then.</summary>
    Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken);

    /// <summary>
    /// Brings PostgreSQL's statistics of the app's tables up to date (ANALYZE), after the day's automatic backup
    /// (AutomaticBackups): a computer turned off without shutting down makes PostgreSQL forget when they're due.
    /// </summary>
    Task AnalyzeAsync(CancellationToken cancellationToken);

    /// <summary>Copies a backup file from elsewhere into <see cref="Folder"/>, to restore it from there.</summary>
    Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken);

    /// <summary>Copies a backup out to <paramref name="destinationPath"/>, replacing a file there.</summary>
    Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken);

    /// <summary>What a file holds, read from the file itself; refused when it isn't a full database backup.</summary>
    Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the database with <paramref name="backup"/>, after a safety backup of it as it is, bringing an earlier
    /// version's up to date; refused for a later version's or another app's.
    /// </summary>
    Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken);

    /// <summary>Deletes a backup file: one copied in to restore and then refused or not used.</summary>
    void Delete(DatabaseBackup backup);

    /// <summary>The database the app uses: the name Reset Database asks to be typed.</summary>
    Task<string> DatabaseNameAsync(CancellationToken cancellationToken);

    /// <summary>Whether the app has a password, which Reset Database then asks for.</summary>
    Task<bool> HasPasswordAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Empties the database, the password with it, after a safety backup (Settings → Backups' Reset Database). Refused unless
    /// <paramref name="typedName"/> is the database's name and <paramref name="password"/> the app's, when it has one.
    /// </summary>
    Task<DatabaseBackup> StartOverAsync(string typedName, string? password, CancellationToken cancellationToken);

    /// <summary>
    /// Proves <paramref name="backup"/> can be restored, by restoring it into a scratch database of its own and dropping it
    /// again, the database untouched (the weekly check, AutomaticBackups).
    /// </summary>
    Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IBackupLibrary"/>
/// <param name="access">The app's password, which Reset Database asks for; null in a library built with none to check, as the tests of the backups alone build it, for which the app has no password.</param>
public sealed class BackupLibrary(IAppDatabases backups, IAccessSettingsRepository? access = null) : IBackupLibrary, IDailyBackups
{
    public string Folder => backups.Folder;

    public void EnsureFolder() => backups.EnsureFolder();

    public IReadOnlyList<DatabaseBackup> List() => backups.List();

    public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) => backups.NewestAsync(cancellationToken);

    public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => backups.NewestTakenAsync(cancellationToken);

    public Task<DatabaseBackup> BackUpNowAsync(CancellationToken cancellationToken) => backups.BackUpAsync(BackupKind.Manual, cancellationToken);

    public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken) =>
        backups.BackUpDailyIfDueAsync(now, cancellationToken);

    public Task AnalyzeAsync(CancellationToken cancellationToken) => backups.AnalyzeAsync(cancellationToken);

    public Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken) => backups.CopyInAsync(sourcePath, cancellationToken);

    public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) =>
        backups.CopyToAsync(backup, destinationPath, cancellationToken);

    public Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken) => backups.InspectAsync(backup, cancellationToken);

    public Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken) => backups.RestoreAsync(backup, cancellationToken);

    public void Delete(DatabaseBackup backup) => backups.Delete(backup);

    public Task<string> DatabaseNameAsync(CancellationToken cancellationToken) => backups.DatabaseNameAsync(cancellationToken);

    public async Task<bool> HasPasswordAsync(CancellationToken cancellationToken) =>
        access is not null && (await access.GetAsync(cancellationToken)).HasPassword;

    public async Task<DatabaseBackup> StartOverAsync(string typedName, string? password, CancellationToken cancellationToken)
    {
        var database = await backups.DatabaseNameAsync(cancellationToken);
        if (!string.Equals(typedName.Trim(), database, StringComparison.Ordinal))
        {
            throw new BusinessRuleException($"That is not {database}, so nothing was changed.");
        }

        if (await HasPasswordAsync(cancellationToken) && !await access!.VerifyAsync(password ?? string.Empty, cancellationToken))
        {
            throw new BusinessRuleException("That is not the application's password, so nothing was changed.");
        }

        return await backups.StartOverAsync(cancellationToken);
    }

    public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) => backups.ProveAsync(backup, cancellationToken);
}
