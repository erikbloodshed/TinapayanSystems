using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.ApplicationCore.Interfaces;

namespace TinapayanMMS.Infrastructure.Services;

/// <inheritdoc cref="IDatabaseUpdater"/>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory, IServerBackups backups) : IDatabaseUpdater
{
    public const string TooNewText =
        "The database has updates this MMS Server doesn't know: a newer MMS Server has updated it. Install that version.";

    public async Task<DatabaseUpdate> EnsureUpToDateAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var database = dbContext.Database;
        List<string> known = [.. database.GetMigrations()];

        // A new server: made, with every update, and nothing to back up.
        if (!await database.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancellationToken))
        {
            await database.MigrateAsync(cancellationToken);
            return new DatabaseUpdate(known, BackupPath: null);
        }

        // From before MMS had a section of its database (DatabaseSections): its tables become the section, after a backup.
        var connectionString = database.GetConnectionString()!;
        List<string> applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];
        var isEarlier = false;
        await using var turn = applied.Count == 0 ? await DatabaseSections.TakeFirstUpdateAsync(connectionString, cancellationToken) : null;
        applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];
        if (applied.Count == 0)
        {
            await using var earlier = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions(DatabaseSections.AtEarlier(connectionString)));
            applied = [.. await earlier.Database.GetAppliedMigrationsAsync(cancellationToken)];
            isEarlier = applied.Count > 0;
        }

        if (applied.Except(known, StringComparer.Ordinal).Any())
        {
            throw new BusinessRuleException(TooNewText);
        }

        List<string> pending = [.. known.Except(applied, StringComparer.Ordinal)];
        if (pending.Count == 0 && !isEarlier)
        {
            return new DatabaseUpdate([], BackupPath: null);
        }

        // A database with data in it is backed up first; an empty one, made by hand to put MMS in, has nothing to lose.
        var backup = applied.Count > 0 ? await backups.BackUpAsync("before-update", cancellationToken) : null;
        if (isEarlier)
        {
            await DatabaseSections.TakeInAsync(connectionString, cancellationToken);
        }

        await database.MigrateAsync(cancellationToken);
        return new DatabaseUpdate(pending, backup);
    }
}
