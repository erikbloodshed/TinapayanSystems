using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Infrastructure.Configurations;

namespace TinapayanMMS.Infrastructure.Services;

/// <summary>
/// A master reset in the database (docs/adr/0028), in one transaction holding the writes' lock, the use case's when it
/// runs in one (IUnitOfWork.RunAsync). The tables come from the model, so one added later
/// is emptied with the rest; only the accounts' keep a row, the administrator's who asked, and what a new database is seeded
/// with comes back: the Warehouse and the VAT and No Tax schemes. A table a kept row points at
/// (the user's default location) can't be truncated while that row stays, so it's emptied by DELETE after the rest, its
/// link cleared first. Ids aren't restarted: a tab another PC remembers finds its record gone, never another in its place.
/// </summary>
public sealed class DatabaseReset(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IDatabaseReset
{
    private static readonly Type[] Kept = [typeof(User), typeof(UserAccessRight), typeof(UserSession)];

    public async Task ResetAsync(int keptUserId, long keptSessionId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var types = dbContext.Model.GetEntityTypes().Where(t => t.GetTableName() is not null).ToList();
        var kept = types.Where(t => Kept.Contains(t.ClrType)).ToList();
        var cleared = types.Except(kept).ToList();

        // What a kept row points at, and what that points at in turn: emptied by DELETE once nothing points at it.
        var held = new List<IEntityType>();
        var pointing = kept.SelectMany(t => t.GetForeignKeys()).ToList();
        while (pointing.Select(fk => fk.PrincipalEntityType).Where(cleared.Contains).Except(held).ToList() is { Count: > 0 } more)
        {
            held.AddRange(more);
            pointing = [.. more.SelectMany(t => t.GetForeignKeys())];
        }

        foreach (var link in kept.SelectMany(t => t.GetForeignKeys()).Where(fk => cleared.Contains(fk.PrincipalEntityType)))
        {
            if (link.IsRequired)
            {
                throw new InvalidOperationException($"{link.DeclaringEntityType.DisplayName()} cannot keep a row through a reset: it needs a {link.PrincipalEntityType.DisplayName()}.");
            }

            var columns = string.Join(", ", link.Properties.Select(p => $"{Quoted(p.GetColumnName())} = NULL"));
            await RunAsync(dbContext, $"UPDATE {TableOf(link.DeclaringEntityType)} SET {columns}", cancellationToken);
        }

        var truncated = cleared.Except(held).Select(TableOf).Distinct();
        await RunAsync(dbContext, $"TRUNCATE {string.Join(", ", truncated)}", cancellationToken);
        foreach (var type in InDeleteOrder(held))
        {
            await RunAsync(dbContext, $"DELETE FROM {TableOf(type)}", cancellationToken);
        }

        await dbContext.UserSessions.Where(s => s.Id != keptSessionId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.UserAccessRights.Where(r => r.UserId != keptUserId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Users.Where(u => u.Id != keptUserId).ExecuteDeleteAsync(cancellationToken);

        dbContext.Locations.Add(LocationConfiguration.Warehouse());
        dbContext.TaxingSchemes.AddRange(TaxingSchemeConfiguration.Seeds());
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // A table pointed at by another still to empty waits for it.
    private static List<IEntityType> InDeleteOrder(List<IEntityType> types)
    {
        var left = types.ToList();
        var order = new List<IEntityType>();
        while (left.Count > 0)
        {
            var next = left.FirstOrDefault(t => !left.Any(o => o != t && o.GetForeignKeys().Any(fk => fk.PrincipalEntityType == t))) ?? left[0];
            order.Add(next);
            left.Remove(next);
        }

        return order;
    }

    private static string TableOf(IEntityType type) =>
        type.GetSchema() is { } schema ? $"{Quoted(schema)}.{Quoted(type.GetTableName()!)}" : Quoted(type.GetTableName()!);

    private static string Quoted(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    // The statement is built from the model's names alone, never from anything typed.
    private static Task<int> RunAsync(TinapayanMMSDbContext dbContext, string sql, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlRawAsync(sql, cancellationToken);
}
