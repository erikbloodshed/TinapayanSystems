using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// <see cref="IDatabaseUpdater"/> over EF Core's migrations, as a restore brings an older backup up to date
/// (PostgresBackups). EF Core takes its migration lock while it applies them, so two copies opening the same database at
/// once don't both apply them: the second finds nothing left to do. What the app changes in the data runs with them, as EF
/// Core's seeding, and one added after its migration ran here counts as an update too
/// (<see cref="AppDatabase{TContext}.OverdueChanges"/>): with no migration to apply, only a migrate would make it.
/// </summary>
/// <param name="app">The app's DbContext, words and names.</param>
/// <param name="backups">Takes the backup before an update. A backup that can't be taken stops the update: none goes ahead without a way back.</param>
public class PostgresUpdater<TContext>(IDbContextFactory<TContext> dbContextFactory, AppDatabase<TContext> app, IDatabaseBackups backups) : IDatabaseUpdater
    where TContext : DbContext
{
    public async Task<DatabaseUpdate> UpdateAsync(Action<int>? applying, CancellationToken cancellationToken) =>
        await UpdateAsync(await backups.RecoverInterruptedRestoreAsync(cancellationToken), applying, cancellationToken);

    private async Task<DatabaseUpdate> UpdateAsync(bool recovered, Action<int>? applying, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var database = dbContext.Database;
        List<string> known = [.. database.GetMigrations()];

        // A new PC, or a database name not used before: made, with every update, and nothing to back up.
        if (!await database.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancellationToken))
        {
            applying?.Invoke(known.Count);
            await database.MigrateAsync(cancellationToken);
            return new DatabaseUpdate(known.Count, null, Created: true, recovered);
        }

        List<string> applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];

        // An empty database, made by hand to put the app in: given every update, as a new one is.
        if (applied.Count == 0 && !await HasTablesAsync(dbContext, cancellationToken))
        {
            applying?.Invoke(known.Count);
            await database.MigrateAsync(cancellationToken);
            return new DatabaseUpdate(known.Count, null, Created: false, recovered);
        }

        var updates = BackupRules.DatabaseUpdatesNeeded(applied, known, app.Words, app.Oldest).Count;
        if (app.OverdueChanges is { } overdue)
        {
            updates += await overdue(dbContext, applied, false, cancellationToken);
        }

        if (updates == 0)
        {
            return new DatabaseUpdate(0, null, Created: false, recovered);
        }

        applying?.Invoke(updates);
        var backup = await backups.BackUpAsync(BackupKind.BeforeUpdate, cancellationToken);
        await database.MigrateAsync(cancellationToken);
        return new DatabaseUpdate(updates, backup, Created: false, recovered);
    }

    private static async Task<bool> HasTablesAsync(TContext dbContext, CancellationToken cancellationToken) =>
        await dbContext.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog', 'information_schema')) AS \"Value\"")
            .SingleAsync(cancellationToken);
}
