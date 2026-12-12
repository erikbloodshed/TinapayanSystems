using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.UseCases.Tests.Database;

/// <summary>Takes nothing, but says what it was asked to take.</summary>
internal sealed class RecordingBackups : IAppDatabases
{
    public List<BackupKind> Kinds { get; } = [];

    public int StartedOver { get; private set; }

    /// <summary>The app's databases on the server, which a new one joins.</summary>
    public List<string> Databases { get; } = ["tinapayanrms"];

    /// <summary>The new databases made, and the backup each was made from (null for an empty one).</summary>
    public List<(string Name, DatabaseBackup? From)> Created { get; } = [];

    public string Folder => @"C:\Backups";

    public Task<string> DatabaseNameAsync(CancellationToken cancellationToken) => Task.FromResult("tinapayanrms");

    public Task<DatabaseBackup> StartOverAsync(CancellationToken cancellationToken)
    {
        StartedOver++;
        return Task.FromResult(new DatabaseBackup(@"C:\Backups\before.backup", "tinapayanrms", BackupKind.BeforeStartOver, new DateTime(2026, 11, 29, 9, 0, 0), 1));
    }

    public Task<DatabaseBackup> BackUpAsync(BackupKind kind, CancellationToken cancellationToken)
    {
        Kinds.Add(kind);
        return Task.FromResult(new DatabaseBackup(@"C:\Backups\taken.backup", "tinapayanrms", kind, new DateTime(2026, 11, 21, 9, 0, 0), 1));
    }

    public void EnsureFolder() => throw new NotSupportedException();

    public IReadOnlyList<DatabaseBackup> List() => throw new NotSupportedException();

    public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task AnalyzeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<MovedData?> MoveInAsync(string from, Action? moving, CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Delete(DatabaseBackup backup) => throw new NotSupportedException();

    public Task<bool> RecoverInterruptedRestoreAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>The databases sized, each time any were.</summary>
    public List<string[]> Sized { get; } = [];

    public Task<IReadOnlyList<string>> ListAppDatabasesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. Databases]);

    public Task<IReadOnlyList<AppDatabase>> SizeAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        Sized.Add([.. names]);
        return Task.FromResult<IReadOnlyList<AppDatabase>>([.. names.Select(name => new AppDatabase(name, 1024))]);
    }

    public Task CreateEmptyAsync(string name, CancellationToken cancellationToken)
    {
        Created.Add((name, null));
        Databases.Add(name);
        return Task.CompletedTask;
    }

    public Task CreateFromBackupAsync(DatabaseBackup backup, string name, CancellationToken cancellationToken)
    {
        Created.Add((name, backup));
        Databases.Add(name);
        return Task.CompletedTask;
    }
}
