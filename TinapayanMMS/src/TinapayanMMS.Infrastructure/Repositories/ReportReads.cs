using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>What the reports read, the names joined in: the items, the movement log, and the purchase orders' lines.</summary>
public sealed class ReportReads(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IReportReads
{
    public async Task<IReadOnlyList<ReportItem>> ItemsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var units = await dbContext.UnitsOfMeasure.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Abbreviation, cancellationToken);
        var categories = await dbContext.ItemCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var suppliers = await dbContext.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var items = await dbContext.Items.AsNoTracking().OrderBy(i => i.Name).ToListAsync(cancellationToken);
        return [.. items.Select(i => new ReportItem(
            i.Id, i.Name, i.CategoryId is { } c ? categories.GetValueOrDefault(c, string.Empty) : string.Empty,
            units.GetValueOrDefault(i.StandardUnitId, string.Empty),
            i.PurchasingUnitId is { } p ? units.GetValueOrDefault(p) : null, i.PurchasingFactor, i.ReorderPoint, i.ReorderQuantity,
            (i.PreferredSupplierId ?? i.LastSupplierId) is { } s ? suppliers.GetValueOrDefault(s, string.Empty) : string.Empty,
            i.IsActive, i.InventoryType == Domain.Enums.InventoryType.Stocked))];
    }

    public async Task<IReadOnlyList<ReportMovement>> MovementsAsync(DateTime before, int? itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var locations = await dbContext.Locations.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken);
        var departments = await dbContext.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);
        var rows = await (
                from movement in dbContext.StockMovements.AsNoTracking()
                join lot in dbContext.StockLots on movement.LotId equals lot.Id
                where movement.OccurredAt < before && (itemId == null || movement.ItemId == itemId)
                orderby movement.OccurredAt, movement.Id
                select new
                {
                    movement.OccurredAt, movement.Type, movement.ItemId, movement.LotId, lot.LotNumber, lot.ExpiryDate,
                    movement.FromLocationId, movement.FromSublocation, movement.ToLocationId, movement.ToSublocation,
                    movement.Quantity, movement.FormNumber, movement.DepartmentId,
                })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ReportMovement(
            r.OccurredAt, r.Type, r.ItemId, r.LotId, r.LotNumber, r.ExpiryDate, Place(locations, r.FromLocationId, r.FromSublocation),
            Place(locations, r.ToLocationId, r.ToSublocation), r.Quantity, r.FormNumber,
            r.DepartmentId is { } d ? departments.GetValueOrDefault(d) : null))];
    }

    public async Task<IReadOnlyList<ReportOrderLine>> OrderLinesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from line in dbContext.Set<PurchaseOrderLine>().AsNoTracking()
                join order in dbContext.PurchaseOrders on line.PurchaseOrderId equals order.Id
                join supplier in dbContext.Suppliers on order.SupplierId equals supplier.Id
                where order.Number != null
                orderby order.OrderedOn descending, order.Id descending, line.SortOrder
                select new ReportOrderLine(
                    order.Id, order.Number!, order.Status, order.OrderedOn, order.ExpectedOn, supplier.Name, line.ItemId, line.StandardQuantity,
                    line.ReceivedStandardQuantity, line.ReturnedStandardQuantity))
            .ToListAsync(cancellationToken);
    }

    private static string? Place(Dictionary<int, string> locations, int? locationId, string? sublocation) =>
        locationId is not { } id ? null
        : string.IsNullOrEmpty(sublocation) ? locations.GetValueOrDefault(id, string.Empty)
        : $"{locations.GetValueOrDefault(id, string.Empty)}/{sublocation}";
}
