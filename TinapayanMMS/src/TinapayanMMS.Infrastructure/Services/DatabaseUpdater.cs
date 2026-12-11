using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.Infrastructure.Services;

/// <inheritdoc cref="IDatabaseUpdater"/>
public sealed class DatabaseUpdater(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory, IDatabaseBackups backups) : IDatabaseUpdater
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

        List<string> applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];
        if (applied.Except(known, StringComparer.Ordinal).Any())
        {
            throw new BusinessRuleException(TooNewText);
        }

        List<string> pending = [.. known.Except(applied, StringComparer.Ordinal)];
        if (pending.Count == 0)
        {
            return new DatabaseUpdate([], BackupPath: null);
        }

        // A database with data in it is backed up first; an empty one, made by hand to put MMS in, has nothing to lose.
        var backup = applied.Count > 0 ? await backups.BackUpAsync("before-update", cancellationToken) : null;
        await database.MigrateAsync(cancellationToken);
        return new DatabaseUpdate(pending, backup);
    }
}
