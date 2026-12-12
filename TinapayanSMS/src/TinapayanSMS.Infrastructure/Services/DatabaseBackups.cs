using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanSMS.ApplicationCore.Rules;

namespace TinapayanSMS.Infrastructure.Services;

/// <summary>
/// <see cref="IDatabaseBackups"/> over PostgreSQL's own tools (PostgresBackups), of TinapayanSMS's database.
/// </summary>
/// <param name="folder">Where the backups go: <see cref="DefaultFolder"/>, or a test's own folder.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="toolTimeout">How long pg_dump or pg_restore may run before it's stopped; half an hour unless a test says otherwise.</param>
/// <param name="takenRecord">Where the backups the app takes are recorded for this Windows user (TakenBackups), or nowhere.</param>
public sealed class DatabaseBackups(
    IDbContextFactory<TinapayanSMSDbContext> dbContextFactory,
    string folder,
    string? toolsFolder = null,
    TimeSpan? toolTimeout = null,
    IViewStateStore? takenRecord = null)
    : PostgresBackups<TinapayanSMSDbContext>(dbContextFactory, App, folder, toolsFolder, toolTimeout, takenRecord)
{
    /// <summary>
    /// %ProgramData%\TinapayanSMS\Backups: one folder on the computer, as the database is one, kept for the Windows user
    /// using the app (BackupFolder).
    /// </summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanSMS", "Backups");

    /// <summary>What the shared backups and updates need to know of TinapayanSMS's database. Its locks' keys are its own.</summary>
    public static AppDatabase<TinapayanSMSDbContext> App { get; } = new()
    {
        Open = connectionString => new TinapayanSMSDbContext(TinapayanSMSDbContext.CreateOptions(connectionString)),
        Words = BackupTexts.Words,
        SwapLockKey = 0x54534D53,
        ProvingLockKey = 0x54534D50,
        ProofCopyPrefix = "tinapayansms-proof-",
        Counted =
        [
            new CountedTable("customers", "customers"),
            new CountedTable("products", "products"),
            new CountedTable("sales orders", "sales_orders"),
        ],
    };
}
