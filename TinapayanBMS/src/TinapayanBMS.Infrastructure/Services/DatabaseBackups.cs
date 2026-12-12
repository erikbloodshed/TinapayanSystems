using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanBMS.ApplicationCore.Rules;

namespace TinapayanBMS.Infrastructure.Services;

/// <summary>
/// <see cref="IDatabaseBackups"/> over PostgreSQL's own tools (PostgresBackups), of TinapayanBMS's database.
/// </summary>
/// <param name="folder">Where the backups go: <see cref="DefaultFolder"/>, or a test's own folder.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="toolTimeout">How long pg_dump or pg_restore may run before it's stopped; half an hour unless a test says otherwise.</param>
/// <param name="takenRecord">Where the backups the app takes are recorded for this Windows user (TakenBackups), or nowhere.</param>
public sealed class DatabaseBackups(
    IDbContextFactory<TinapayanBMSDbContext> dbContextFactory,
    string folder,
    string? toolsFolder = null,
    TimeSpan? toolTimeout = null,
    IViewStateStore? takenRecord = null)
    : PostgresBackups<TinapayanBMSDbContext>(dbContextFactory, App, folder, toolsFolder, toolTimeout, takenRecord)
{
    /// <summary>
    /// %ProgramData%\TinapayanBMS\Backups: one folder on the computer, as the database is one, kept for the Windows user
    /// using the app (BackupFolder).
    /// </summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanBMS", "Backups");

    /// <summary>What the shared backups and updates need to know of TinapayanBMS's database. Its locks' keys are its own.</summary>
    public static AppDatabase<TinapayanBMSDbContext> App { get; } = new()
    {
        Open = connectionString => new TinapayanBMSDbContext(TinapayanBMSDbContext.CreateOptions(connectionString)),
        Words = BackupTexts.Words,
        SwapLockKey = 0x54424D53,
        ProvingLockKey = 0x54424D50,
        ProofCopyPrefix = "tinapayanbms-proof-",
        Counted =
        [
            new CountedTable("groups", "component_groups"),
            new CountedTable("packs", "packs"),
            new CountedTable("saved plans", "saved_plans"),
            new CountedTable("mixes", "recipe_mixes"),
        ],
    };
}
