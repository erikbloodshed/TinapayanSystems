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

    public async Task<IReadOnlyList<string>> EnsureUpToDateAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var database = dbContext.Database;
        List<string> known = [.. database.GetMigrations()];

        // A new server: made, with every update, and nothing to back up.
        if (!await database.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancellationToken))
        {
            await database.MigrateAsync(cancellationToken);
            return known;
        }

        List<string> applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];
        if (applied.Except(known, StringComparer.Ordinal).Any())
        {
            throw new BusinessRuleException(TooNewText);
        }

        List<string> pending = [.. known.Except(applied, StringComparer.Ordinal)];
        if (pending.Count == 0)
        {
            return [];
        }

        // A database with data in it is backed up first; an empty one, made by hand to put MMS in, has nothing to lose.
        if (applied.Count > 0)
        {
            await backups.BackUpAsync("before-update", cancellationToken);
        }

        await database.MigrateAsync(cancellationToken);
        return pending;
    }
}
