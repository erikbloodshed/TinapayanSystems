using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.ApplicationCore.Interfaces;

namespace TinapayanMMS.Infrastructure.Services;

/// <summary>
/// MMS Server's backups over PostgreSQL's own tools (PostgresBackups), of TinapayanMMS's section of the database, and what
/// the app's Settings asks of them (<see cref="IServerBackups"/>).
/// </summary>
/// <param name="folder">Where the backups go: the server's backups folder, or a test's own.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="takenRecord">Where the backups the server takes are recorded (TakenBackups): the weekly proof restores only those.</param>
public sealed class DatabaseBackups(
    IDbContextFactory<TinapayanMMSDbContext> dbContextFactory, string folder, string? toolsFolder = null, IViewStateStore? takenRecord = null)
    : PostgresBackups<TinapayanMMSDbContext>(dbContextFactory, App, folder, toolsFolder, takenRecord: takenRecord), IServerBackups
{
    /// <summary>What the shared backups and updates need to know of TinapayanMMS's database. Its locks' keys are its own.</summary>
    public static AppDatabase<TinapayanMMSDbContext> App { get; } = new()
    {
        Open = connectionString => new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(connectionString)),
        Words = new BackupWords("TinapayanMMS"),
        SwapLockKey = 0x544D4D53,
        ProvingLockKey = 0x544D4D50,
        ProofCopyPrefix = "tinapayanmms-proof-",
        SettingsFile = "server.json",
        Counted =
        [
            new CountedTable("items", "items"),
            new CountedTable("suppliers", "suppliers"),
            new CountedTable("purchase orders", "purchase_orders"),
        ],
    };

    /// <summary>The folder is the service's, closed to other Windows users by its setup (Setup-Server.ps1), so it's only made.</summary>
    public override void EnsureFolder() => Directory.CreateDirectory(Folder);

    async Task<string> IServerBackups.BackUpAsync(BackupKind kind, CancellationToken cancellationToken) =>
        (await BackUpAsync(kind, cancellationToken)).Path;

    IReadOnlyList<BackupFile> IServerBackups.List() =>
        [.. List().Select(backup => new BackupFile(Path.GetFileName(backup.Path), backup.TakenAt, backup.SizeBytes))];

    public DatabaseBackup? NewestAutomatic() => List().Where(backup => backup.Kind == BackupKind.Automatic).MaxBy(backup => backup.TakenAt);

    public void EnsureCanCopyTo(string folder)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            throw new BusinessRuleException(@"Type the folder in full, as it is on the server's computer: E:\MMS Backups.");
        }

        if (Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("That is the folder the backups are in already. Choose one on another disk, such as a USB stick.");
        }

        if (!Directory.Exists(folder))
        {
            throw new BusinessRuleException($"MMS Server does not find the folder {folder} on its computer. Make it there first, and check the drive's letter.");
        }

        var trial = Path.Combine(folder, $"tinapayanmms-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(trial, []);
            File.Delete(trial);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BusinessRuleException(
                $"MMS Server may not write in {folder}. A folder of one person's, such as their OneDrive or Documents, is closed to it: choose one on a USB stick, "
                + @"or let NT SERVICE\TinapayanMMSServer change that folder (its Properties, Security).", ex);
        }
    }
}
