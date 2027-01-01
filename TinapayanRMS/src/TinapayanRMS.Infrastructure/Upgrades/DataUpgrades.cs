using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.Infrastructure.Migrations;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// The one-time changes to the data that a schema change needs, each made once on each database, as it's migrated. EF
/// Core runs them through its seeding hook (TinapayanRMSDbContext.Configure) after the migrations, whether the database is
/// updated by `dotnet ef database update` or a restored backup is brought up to date. Not inside the migrations'
/// transaction: EF Core 11 commits each migration as it's applied, and seeds after, each upgrade committing with its
/// record, so one that fails leaves the migrations applied and itself to be made on the next migrate (the app takes a
/// backup before either). Each is recorded in data_upgrades and never made again.
/// Migrations only change the schema: they come only from `dotnet ef migrations add`.
/// </summary>
internal static class DataUpgrades
{
    /// <summary>
    /// Every upgrade, oldest first: its name, the migration whose schema it needs, and what it does. It runs against the
    /// schema the migrations leave, so it can't read a column a later migration drops.
    /// </summary>
    private static readonly IReadOnlyList<(string Id, string Migration, Func<TinapayanRMSDbContext, CancellationToken, Task> Run)> All =
    [
        ("2026-11-05 section names", MigrationId<_20261105040552_StoreSectionNames>(), SectionNamesUpgrade.RunAsync),
        ("2026-11-05 target buffers", MigrationId<RawMaterialTargetCostBuffer>(), TargetBuffersUpgrade.RunAsync),
        ("2026-11-09 innovation stage", MigrationId<InitialCreate>(), InnovationStageUpgrade.RunAsync),
        ("2026-11-12 product folders", MigrationId<_20261112122740_ProductFolders>(), ProductFoldersUpgrade.RunAsync),
        ("2026-11-26 roles into other sections", MigrationId<_20261126144828_RoleCanGoIntoOtherSections>(), RolesIntoOtherSectionsUpgrade.RunAsync),
        ("2027-01-01 stages to folders", MigrationId<_20270101013448_StagesToFolders>(), StagesToFoldersUpgrade.RunAsync),
    ];

    /// <summary>
    /// The oldest migration a database must have before this version brings it up to date (BackupRules.UpdatesNeeded,
    /// DatabaseUpdatesNeeded). The upgrades of 2026-12-03 and 2026-12-04 (brand price packs, suppliers, packaging line
    /// units) read columns DropLegacyColumns dropped (2026-12-04), and an upgrade runs after every migration, so on a
    /// database from before them they'd find the columns gone: its prices would be read per base unit and its suppliers and
    /// packaging units lost. Such a database goes through the version before the drop first.
    /// </summary>
    public static string OldestUpdatable { get; } = MigrationId<_20261203210012_PackagingLineUnits>();

    /// <summary>
    /// The upgrades retired with the columns they read (DropLegacyColumns, 2026-12-04). A database that has had upgrades but
    /// not these is from before them, though it may have their migrations (had its seeding never finished): the app's update
    /// and a restore refuse it before migrating (<see cref="OverdueAsync"/>). `dotnet ef database update` doesn't ask, and
    /// has committed the drop by the time its seeding refuses (<see cref="RunAsync"/>), so the refusal there only stops it
    /// passing for brought up to date: run it on a copy. A new database, with none recorded, has nothing for them to carry
    /// over, and has them recorded as made.
    /// </summary>
    private static readonly string[] Retired = ["2026-12-03 brand price packs", "2026-12-03 suppliers", "2026-12-04 packaging line units"];

    /// <summary>
    /// The seeding's refusal (<see cref="RunAsync"/>), which only a migrate that didn't ask first reaches, as dotnet ef
    /// database update doesn't: by then its migrations are committed, the drop of the retired upgrades' columns among them.
    /// </summary>
    internal const string MigratedPastRetiredText =
        "This database is from before the data upgrades of 3 and 4 December 2026 (brand price packs, suppliers, packaging line units), which version 1.0.678 was the last to make. Its migrations have been applied, and with them the drop of the columns those upgrades read, so it cannot be brought up to date: restore it from the backup it came from, and bring that through version 1.0.678 first.";

    /// <summary>The migration that made data_upgrades, which no upgrade can be recorded without.</summary>
    private static readonly string TableMigration = MigrationId<_20261105040552_StoreSectionNames>();

    /// <summary>
    /// Makes every upgrade <paramref name="context"/>'s database hasn't had yet, in order, recording each. One whose migration
    /// isn't applied waits, as when a database is migrated back to an earlier migration.
    /// </summary>
    public static async Task RunAsync(DbContext context, CancellationToken cancellationToken)
    {
        var dbContext = (TinapayanRMSDbContext)context;
        HashSet<string> migrations = [.. await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)];
        if (!migrations.Contains(TableMigration))
        {
            return;
        }

        HashSet<string> applied = [.. await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(cancellationToken)];
        if (!Retired.All(applied.Contains))
        {
            RefuseFromBeforeRetired(applied, MigratedPastRetiredText);

            // A new database: this version made it, so nothing it holds ever needed them, even if it's migrated only part
            // way (as the tests do). Recorded now, rather than once it's past their migrations, or the upgrades it has had
            // by then would make it look like one from before them.
            foreach (var id in Retired)
            {
                dbContext.DataUpgrades.Add(new DataUpgrade { Id = id, AppliedAt = dbContext.LocalNow() });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        foreach (var (id, _, run) in All.Where(u => migrations.Contains(u.Migration) && !applied.Contains(u.Id)))
        {
            await run(dbContext, cancellationToken);
            dbContext.DataUpgrades.Add(new DataUpgrade { Id = id, AppliedAt = dbContext.LocalNow() });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// The upgrades <paramref name="dbContext"/>'s database is due and hasn't had: their migration is applied, but they
    /// aren't recorded. One added to the app after its migration ran on this database (tied to an earlier migration, as
    /// "2026-11-09 innovation stage" is to InitialCreate) is one, and only a migrate makes it (<see cref="RunAsync"/>, EF
    /// Core's seeding), so the updater counts it as an update even with no migration to apply (DatabaseUpdater, and a
    /// restore's DatabaseBackups.BringUpToDateAsync). Those of a migration not applied yet come with it. A database that
    /// has had upgrades but not the retired ones is refused with <paramref name="tooOldText"/> (<see cref="Retired"/>).
    /// </summary>
    public static async Task<IReadOnlyList<string>> OverdueAsync(
        TinapayanRMSDbContext dbContext, IReadOnlyCollection<string> appliedMigrations, string tooOldText, CancellationToken cancellationToken)
    {
        if (!appliedMigrations.Contains(TableMigration))
        {
            return [];
        }

        HashSet<string> made = [.. await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(cancellationToken)];
        RefuseFromBeforeRetired(made, tooOldText);
        return [.. All.Where(u => appliedMigrations.Contains(u.Migration) && !made.Contains(u.Id)).Select(u => u.Id)];
    }

    /// <summary>The same, for EF Core's synchronous Migrate, which `dotnet ef database update` runs, with no context to keep.</summary>
    // EF Core's seeding hook for Migrate is synchronous, and only dotnet-ef's own process, with no UI thread, calls it: the
    // app migrates with MigrateAsync, which seeds by RunAsync.
#pragma warning disable RS0030 // The one wait on async work allowed in Infrastructure (approved 2026-11-22, ADR 0010).
    public static void Run(DbContext context) => RunAsync(context, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore RS0030

    private static void RefuseFromBeforeRetired(HashSet<string> made, string tooOldText)
    {
        if (made.Count > 0 && !Retired.All(made.Contains))
        {
            throw new BusinessRuleException(tooOldText);
        }
    }

    private static string MigrationId<TMigration>()
        where TMigration : Migration =>
        typeof(TMigration).GetCustomAttribute<MigrationAttribute>()!.Id;
}
