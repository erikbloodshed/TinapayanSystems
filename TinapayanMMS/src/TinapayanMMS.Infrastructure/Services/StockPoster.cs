using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Services;

/// <summary>
/// The only writer of stock levels and movements (docs/adr/0022), in the saving use case's transaction (it joins it). It
/// locks the items' rows FOR UPDATE in id order, so two postings of one item wait for each other; takes each level down
/// or up, refusing one that would go below 0 unless the business allows negative stock (Settings → Stock and Purchasing, read
/// here in the same transaction), naming the item and place; writes each movement; and remembers a sublocation it hasn't
/// seen. Stock is kept by place, with no lots (docs/adr/0049). TinapayanHub's StockPoster, without the costs.
/// </summary>
public sealed class StockPoster(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockPoster
{
    public async Task PostAsync(IReadOnlyList<StockPosting> postings, int userId, CancellationToken cancellationToken)
    {
        if (postings.Count == 0)
        {
            return;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        int[] itemIds = [.. postings.Select(p => p.ItemId).Distinct().Order()];
        var items = (await dbContext.Items
                .FromSql($"SELECT * FROM items WHERE id = ANY({itemIds}) ORDER BY id FOR UPDATE")
                .Select(i => new LockedItem(i.Id, i.Name, i.StandardUnitId))
                .ToListAsync(cancellationToken))
            .ToDictionary(i => i.Id);
        var now = dbContext.LocalNow();
        var allowsNegative = await AllowsNegativeAsync(dbContext, cancellationToken);
        var levels = new Dictionary<(int Item, int Location, string Sublocation), StockLevel>();
        foreach (var posting in postings)
        {
            if (posting.Quantity <= 0m || (posting.From is null && posting.To is null))
            {
                throw new ArgumentException("A posting moves above 0, from somewhere or to somewhere.", nameof(postings));
            }

            var item = items.GetValueOrDefault(posting.ItemId) ?? throw new BusinessRuleException("That item no longer exists.");
            if (posting.From is { } from)
            {
                var level = await LevelAsync(dbContext, levels, posting, from, cancellationToken);
                if (!allowsNegative && level.Quantity < posting.Quantity)
                {
                    throw new BusinessRuleException(await ShortTextAsync(dbContext, item, posting, from, level.Quantity, cancellationToken));
                }

                level.Quantity -= posting.Quantity;
            }

            if (posting.To is { } to)
            {
                var level = await LevelAsync(dbContext, levels, posting, to, cancellationToken);
                level.Quantity += posting.Quantity;
                await RememberSublocationAsync(dbContext, to, cancellationToken);
            }

            dbContext.StockMovements.Add(new StockMovement
            {
                OccurredAt = now,
                Type = posting.Type,
                ItemId = posting.ItemId,
                Quantity = posting.Quantity,
                FromLocationId = posting.From?.LocationId,
                FromSublocation = posting.From?.Sublocation,
                ToLocationId = posting.To?.LocationId,
                ToSublocation = posting.To?.Sublocation,
                DepartmentId = posting.DepartmentId,
                FormType = posting.FormType,
                FormId = posting.FormId,
                FormNumber = posting.FormNumber,
                UserId = userId,
                Remarks = posting.Remarks,
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RescaleAsync(int itemId, decimal perOld, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM items WHERE id = {itemId} FOR UPDATE", cancellationToken);
        await dbContext.StockLevels.Where(l => l.ItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Quantity, l => l.Quantity * perOld), cancellationToken);
        await dbContext.StockMovements.Where(m => m.ItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.Quantity, m => m.Quantity * perOld), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Whether the business lets a posting take a level below 0 (docs/adr/0022), read in the posting's own transaction so a
    // Settings save can't land between the check and the write. No row reads as the default, which is off.
    private static async Task<bool> AllowsNegativeAsync(TinapayanMMSDbContext dbContext, CancellationToken cancellationToken) =>
        await dbContext.StoresSettings.AsNoTracking()
            .Select(s => s.AllowsNegativeStock)
            .SingleOrDefaultAsync(cancellationToken);

    // The level of the posting's item at the place, read once per posting and kept for the next that touches it; a new one at 0.
    private static async Task<StockLevel> LevelAsync(
        TinapayanMMSDbContext dbContext, Dictionary<(int, int, string), StockLevel> levels, StockPosting posting, StockPlace place, CancellationToken cancellationToken)
    {
        var key = (posting.ItemId, place.LocationId, place.Sublocation.ToUpperInvariant());
        if (levels.TryGetValue(key, out var known))
        {
            return known;
        }

        var level = await dbContext.StockLevels.SingleOrDefaultAsync(
            l => l.ItemId == posting.ItemId && l.LocationId == place.LocationId && l.Sublocation == place.Sublocation,
            cancellationToken);
        if (level is null)
        {
            level = new StockLevel { ItemId = posting.ItemId, LocationId = place.LocationId, Sublocation = place.Sublocation };
            dbContext.StockLevels.Add(level);
        }

        levels[key] = level;
        return level;
    }

    private static async Task RememberSublocationAsync(TinapayanMMSDbContext dbContext, StockPlace place, CancellationToken cancellationToken)
    {
        if (place.Sublocation.Length == 0
            || await dbContext.Set<Sublocation>().AnyAsync(s => s.LocationId == place.LocationId && s.Name == place.Sublocation, cancellationToken)
            || dbContext.ChangeTracker.Entries<Sublocation>().Any(e => e.Entity.LocationId == place.LocationId && string.Equals(e.Entity.Name, place.Sublocation, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        dbContext.Add(new Sublocation { LocationId = place.LocationId, Name = place.Sublocation });
    }

    private static async Task<string> ShortTextAsync(
        TinapayanMMSDbContext dbContext, LockedItem item, StockPosting posting, StockPlace from, decimal onHand, CancellationToken cancellationToken)
    {
        var location = await dbContext.Locations.AsNoTracking().Where(l => l.Id == from.LocationId).Select(l => l.Name).SingleOrDefaultAsync(cancellationToken) ?? "?";
        var unit = await dbContext.UnitsOfMeasure.AsNoTracking().Where(u => u.Id == item.StandardUnitId).Select(u => u.Abbreviation).SingleOrDefaultAsync(cancellationToken) ?? string.Empty;
        var place = from.Sublocation.Length == 0 ? location : $"{location}/{from.Sublocation}";
        return StockRules.ShortText(item.Name, place, onHand, posting.Quantity, unit);
    }

    /// <summary>What's read of an item as its row is locked: raw SQL can't fill its measurements (EF Core looks for them under names of its own).</summary>
    private sealed record LockedItem(int Id, string Name, int StandardUnitId);
}
