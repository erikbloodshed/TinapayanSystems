using Tinapayan.Shared.Core.Interfaces;

namespace TinapayanSMS.Components.Tests.Fixtures;

/// <summary>
/// A backups folder with nothing in it, for a test that draws Settings → Backups: the app's own reads the PC's real folder
/// under ProgramData. Anything that would take, copy or restore a backup isn't for these tests. As TinapayanRMS's.
/// </summary>
public sealed class EmptyBackups : IDatabaseBackups
{
    public string Folder => @"C:\ProgramData\TinapayanSMS\Backups";

    public void EnsureFolder()
    {
    }

    public IReadOnlyList<DatabaseBackup> List() => [];

    public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

    public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

    public Task<DatabaseBackup> BackUpAsync(BackupKind kind, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task AnalyzeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

    public Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<MovedData?> MoveInAsync(string from, Action? moving, CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Delete(DatabaseBackup backup) => throw new NotSupportedException();

    public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> RecoverInterruptedRestoreAsync(CancellationToken cancellationToken) => Task.FromResult(false);
}
