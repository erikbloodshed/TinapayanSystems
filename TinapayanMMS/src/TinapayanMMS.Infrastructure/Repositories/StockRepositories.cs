using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>
/// Stock as the screens read it: an item's lots by place, and its movements. A lot at a place shows while its level isn't
/// 0, so stock that's gone negative is never out of sight; where the shop allows negative stock (Settings → Stock and
/// Purchasing, docs/adr/0022) one at 0 shows too, so a release can take a lot whose receipt isn't typed in yet.
/// </summary>
public sealed class StockReads(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockReads
{
    public async Task<IReadOnlyList<LotAtPlace>> LotsOfAsync(int itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var allowsNegative = await AllowsNegativeAsync(dbContext, cancellationToken);
        return await (
                from level in dbContext.StockLevels.AsNoTracking()
                join lot in dbContext.StockLots on level.LotId equals lot.Id
                join location in dbContext.Locations on level.LocationId equals location.Id
                where level.ItemId == itemId && (level.Quantity != 0 || allowsNegative)
                orderby lot.ExpiryDate, lot.ReceivedOn, location.Name, level.Sublocation
                select new LotAtPlace(level.ItemId, lot.Id, lot.LotNumber, lot.ExpiryDate, lot.ReceivedOn, location.Id, location.Name, level.Sublocation, level.Quantity))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LotAtPlace>> AllLotsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var allowsNegative = await AllowsNegativeAsync(dbContext, cancellationToken);
        return await (
                from level in dbContext.StockLevels.AsNoTracking()
                join lot in dbContext.StockLots on level.LotId equals lot.Id
                join location in dbContext.Locations on level.LocationId equals location.Id
                where level.Quantity != 0 || allowsNegative
                orderby level.ItemId, lot.ExpiryDate, lot.ReceivedOn, location.Name, level.Sublocation
                select new LotAtPlace(level.ItemId, lot.Id, lot.LotNumber, lot.ExpiryDate, lot.ReceivedOn, location.Id, location.Name, level.Sublocation, level.Quantity))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, StockLot>> LotsByIdAsync(IReadOnlyCollection<int> lotIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, decimal>> OnHandAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await dbContext.StockLevels.GroupBy(l => l.ItemId).Select(g => new { ItemId = g.Key, Quantity = g.Sum(l => l.Quantity) }).ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.ItemId, r => r.Quantity);
    }

    public async Task<IReadOnlyList<ItemMovement>> MovementsOfAsync(int itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await (
                from movement in dbContext.StockMovements.AsNoTracking()
                join lot in dbContext.StockLots on movement.LotId equals lot.Id
                join user in dbContext.Users on movement.UserId equals user.Id
                join source in dbContext.Locations on movement.FromLocationId equals source.Id into sources
                from fromLocation in sources.DefaultIfEmpty()
                join target in dbContext.Locations on movement.ToLocationId equals target.Id into targets
                from toLocation in targets.DefaultIfEmpty()
                join asking in dbContext.Departments on movement.DepartmentId equals asking.Id into askers
                from department in askers.DefaultIfEmpty()
                where movement.ItemId == itemId
                orderby movement.Id
                select new
                {
                    movement.Id, movement.OccurredAt, movement.Type, lot.LotNumber, movement.Quantity,
                    From = fromLocation == null ? null : fromLocation.Name, movement.FromSublocation,
                    To = toLocation == null ? null : toLocation.Name, movement.ToSublocation,
                    movement.FormType, movement.FormId, movement.FormNumber, Department = department == null ? null : department.Name, user.FullName,
                })
            .ToListAsync(cancellationToken);

        // A receipt and a return name the order itself (docs/adr/0045), which the stock card opens for them.
        return [.. rows.Select(r => new ItemMovement(
            r.Id, r.OccurredAt, r.Type, r.LotNumber, r.Quantity, Place(r.From, r.FromSublocation), Place(r.To, r.ToSublocation),
            r.FormType, r.FormId, r.FormNumber, r.Department, r.FullName,
            r.FormType == FormNumbers.PurchaseOrders ? r.FormId : null))];
    }

    public async Task<bool> HoldsStockAsync(int locationId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockLevels.AnyAsync(l => l.LocationId == locationId && l.Quantity != 0, cancellationToken);
    }

    // Whether the shop allows negative stock, which widens what a lot list shows. No row reads as the default, which is off.
    private static async Task<bool> AllowsNegativeAsync(TinapayanMMSDbContext dbContext, CancellationToken cancellationToken) =>
        await dbContext.StoresSettings.AsNoTracking().Select(s => s.AllowsNegativeStock).SingleOrDefaultAsync(cancellationToken);

    private static string? Place(string? location, string? sublocation) =>
        location is null ? null : string.IsNullOrEmpty(sublocation) ? location : $"{location}/{sublocation}";
}
