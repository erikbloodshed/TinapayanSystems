using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>
/// Stock as the screens read it: an item's stock by place (docs/adr/0049), and its movements. A place shows while its level
/// isn't 0, so stock that's gone negative is never out of sight; where the business allows negative stock (Settings → Stock and
/// Purchasing, docs/adr/0022) one at 0 shows too, so a material transfer can take from a place whose receipt isn't typed in yet.
/// </summary>
public sealed class StockReads(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockReads
{
    public async Task<IReadOnlyList<StockAtPlace>> StockOfAsync(int itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var allowsNegative = await AllowsNegativeAsync(dbContext, cancellationToken);
        return await (
                from level in dbContext.StockLevels.AsNoTracking()
                join location in dbContext.Locations on level.LocationId equals location.Id
                where level.ItemId == itemId && (level.Quantity != 0 || allowsNegative)
                orderby location.Name, level.Sublocation
                select new StockAtPlace(level.ItemId, location.Id, location.Name, level.Sublocation, level.Quantity))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StockAtPlace>> AllStockAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var allowsNegative = await AllowsNegativeAsync(dbContext, cancellationToken);
        return await (
                from level in dbContext.StockLevels.AsNoTracking()
                join location in dbContext.Locations on level.LocationId equals location.Id
                where level.Quantity != 0 || allowsNegative
                orderby level.ItemId, location.Name, level.Sublocation
                select new StockAtPlace(level.ItemId, location.Id, location.Name, level.Sublocation, level.Quantity))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ItemOrderRow>> OrdersOfAsync(int itemId, bool purchaseOrders, bool transfers, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        List<(ItemOrderRow Row, int SortOrder)> rows = [];
        if (purchaseOrders)
        {
            var lines = await (
                    from order in dbContext.PurchaseOrders.AsNoTracking()
                    from line in order.Lines
                    join supplier in dbContext.Suppliers on order.SupplierId equals supplier.Id
                    join unit in dbContext.UnitsOfMeasure on line.UnitId equals unit.Id
                    where line.ItemId == itemId
                    select new { Order = order, LineId = line.Id, Supplier = supplier.Name, line.Quantity, unit.Abbreviation, line.UnitPrice, line.SortOrder })
                .ToListAsync(cancellationToken);
            rows.AddRange(lines.Select(l => (new ItemOrderRow(
                FormNumbers.PurchaseOrders, l.Order.Id, l.LineId, l.Order.Number, l.Order.OrderedOn, l.Supplier, l.Order.Status, null, l.Quantity, l.Abbreviation,
                VatRules.Paid(l.UnitPrice, l.Order.VatType, l.Order.TaxRate)), l.SortOrder)));
        }

        if (transfers)
        {
            var lines = await (
                    from transfer in dbContext.MaterialTransfers.AsNoTracking()
                    from line in transfer.Lines
                    join department in dbContext.Departments on transfer.DepartmentId equals department.Id
                    join unit in dbContext.UnitsOfMeasure on line.UnitId equals unit.Id
                    where line.ItemId == itemId && !line.Removed
                    select new { transfer.Id, LineId = line.Id, transfer.Number, transfer.TransferredOn, Department = department.Name, transfer.Status, line.Quantity, unit.Abbreviation, line.SortOrder })
                .ToListAsync(cancellationToken);
            rows.AddRange(lines.Select(l => (new ItemOrderRow(
                FormNumbers.MaterialTransfers, l.Id, l.LineId, l.Number, l.TransferredOn, l.Department, null, l.Status, l.Quantity, l.Abbreviation, null), l.SortOrder)));
        }

        return [.. rows
            .OrderBy(r => r.Row.On).ThenBy(r => r.Row.FormType == FormNumbers.PurchaseOrders ? 0 : 1).ThenBy(r => r.Row.FormId).ThenBy(r => r.SortOrder)
            .Select(r => r.Row)];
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
                    movement.Id, movement.OccurredAt, movement.Type, movement.Quantity,
                    From = fromLocation == null ? null : fromLocation.Name, movement.FromSublocation,
                    To = toLocation == null ? null : toLocation.Name, movement.ToSublocation,
                    movement.FormType, movement.FormId, movement.FormNumber, Department = department == null ? null : department.Name, user.FullName,
                })
            .ToListAsync(cancellationToken);

        // A receipt and a return name the order itself (docs/adr/0045), which the stock card opens for them.
        return [.. rows.Select(r => new ItemMovement(
            r.Id, r.OccurredAt, r.Type, r.Quantity, Place(r.From, r.FromSublocation), Place(r.To, r.ToSublocation),
            r.FormType, r.FormId, r.FormNumber, r.Department, r.FullName,
            r.FormType == FormNumbers.PurchaseOrders ? r.FormId : null))];
    }

    public async Task<bool> HoldsStockAsync(int locationId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockLevels.AnyAsync(l => l.LocationId == locationId && l.Quantity != 0, cancellationToken);
    }

    // Whether the business allows negative stock, which widens what a list of places shows. No row reads as the default, which is off.
    private static async Task<bool> AllowsNegativeAsync(TinapayanMMSDbContext dbContext, CancellationToken cancellationToken) =>
        await dbContext.StoresSettings.AsNoTracking().Select(s => s.AllowsNegativeStock).SingleOrDefaultAsync(cancellationToken);

    private static string? Place(string? location, string? sublocation) =>
        location is null ? null : string.IsNullOrEmpty(sublocation) ? location : $"{location}/{sublocation}";
}
