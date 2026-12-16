using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>A form's next number from form_series, under the series' row lock, in the use case's transaction.</summary>
public sealed class FormNumberSource(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IFormNumberSource
{
    public async Task<string> TakeNumberAsync(string series, int year, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        // A year's first number makes its row; a second PC making it at the same moment waits on the key, then finds it.
        await dbContext.Database.ExecuteSqlAsync($"INSERT INTO form_series (series, year, next) VALUES ({series}, {year}, 1) ON CONFLICT DO NOTHING", cancellationToken);
        var row = await dbContext.FormSeries.FromSql($"SELECT * FROM form_series WHERE series = {series} AND year = {year} FOR UPDATE").SingleAsync(cancellationToken);
        var number = row.Next;
        row.Next++;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationCore.Rules.FormNumbers.Of(series, year, number);
    }
}

/// <summary>
/// The purchase orders; a save keeps each line's id, which a receipt's line refers to. An order is read at the step it's
/// at now (PurchaseOrderRules.Now): one from before orders were open once saved reads as open (docs/adr/0041).
/// </summary>
public sealed class PurchaseOrderRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IPurchaseOrderRepository
{
    // Open, and the steps from before that read as open.
    private static readonly PurchaseOrderStatus[] OnOrderSteps =
    [
        PurchaseOrderStatus.Draft, PurchaseOrderStatus.Submitted, PurchaseOrderStatus.Approved,
        PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived,
    ];

    public async Task<IReadOnlyList<PurchaseOrder>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var orders = await dbContext.PurchaseOrders.AsNoTracking().Include(o => o.Lines).OrderByDescending(o => o.OrderedOn).ThenByDescending(o => o.Id).ToListAsync(cancellationToken);
        orders.ForEach(o => o.Status = PurchaseOrderRules.Now(o.Status));
        return orders;
    }

    public async Task<PurchaseOrder?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var order = await dbContext.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is not null)
        {
            order.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
            order.Status = PurchaseOrderRules.Now(order.Status);
        }

        return order;
    }

    public async Task<int> SaveAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        order.UpdatedAt = dbContext.LocalNow();
        if (order.Id == 0)
        {
            // A new order's lines are new, whatever they were copied from.
            foreach (var line in order.Lines)
            {
                line.Id = 0;
            }

            dbContext.PurchaseOrders.Add(order);
        }
        else
        {
            var kept = order.Lines.Where(l => l.Id != 0).Select(l => l.Id).ToList();
            await dbContext.Set<PurchaseOrderLine>().Where(l => l.PurchaseOrderId == order.Id && !kept.Contains(l.Id)).ExecuteDeleteAsync(cancellationToken);
            foreach (var line in order.Lines)
            {
                line.PurchaseOrderId = order.Id;
            }

            dbContext.PurchaseOrders.Update(order);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return order.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.PurchaseOrders.Where(o => o.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, decimal>> OnOrderAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await (
                from line in dbContext.Set<PurchaseOrderLine>()
                join order in dbContext.PurchaseOrders on line.PurchaseOrderId equals order.Id
                where OnOrderSteps.Contains(order.Status) && line.StandardQuantity > line.ReceivedStandardQuantity
                group line by line.ItemId into byItem
                select new { ItemId = byItem.Key, Quantity = byItem.Sum(l => l.StandardQuantity - l.ReceivedStandardQuantity) })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.ItemId, r => r.Quantity);
    }

    public async Task LockAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM purchase_orders WHERE id = {id} FOR UPDATE", cancellationToken);
    }

    public async Task<IReadOnlyList<int>> MoveToSupplierAsync(int id, int fromSupplierId, int toSupplierId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var now = dbContext.LocalNow();
        var ofOrder = dbContext.Receipts.Where(r => r.PurchaseOrderId == id).Select(r => r.Id);
        var lines = dbContext.Set<ReceiptLine>().Where(l => l.LotId != null);

        // A lot another receipt brought in too stays whose it was: the order's goods are only part of it.
        var lotIds = lines.Where(l => ofOrder.Contains(l.ReceiptId)).Select(l => l.LotId!.Value);
        var shared = lines.Where(l => !ofOrder.Contains(l.ReceiptId)).Select(l => l.LotId!.Value);
        await dbContext.StockLots.Where(l => lotIds.Contains(l.Id) && !shared.Contains(l.Id) && l.SupplierId == fromSupplierId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.SupplierId, toSupplierId), cancellationToken);

        // An item's last supplier, set by a receipt's accepted lines as it posts (ReceiptPosting), moves when the order's
        // receipt is the latest to accept the item: a later one from another order set it since, and a rejected line never did.
        List<int> moved = [];
        var itemIds = await dbContext.Set<ReceiptLine>().Where(l => ofOrder.Contains(l.ReceiptId) && !l.IsRejected).Select(l => l.ItemId).Distinct().ToListAsync(cancellationToken);
        foreach (var itemId in itemIds)
        {
            var latestOrder = await dbContext.Receipts
                .Where(r => r.Status == ReceiptStatus.Posted && r.Lines.Any(l => l.ItemId == itemId && !l.IsRejected))
                .OrderByDescending(r => r.PostedAt).ThenByDescending(r => r.Id)
                .Select(r => r.PurchaseOrderId)
                .FirstOrDefaultAsync(cancellationToken);
            if (latestOrder == id
                && await dbContext.Items.Where(i => i.Id == itemId && i.LastSupplierId == fromSupplierId)
                    .ExecuteUpdateAsync(set => set.SetProperty(i => i.LastSupplierId, toSupplierId), cancellationToken) > 0)
            {
                moved.Add(itemId);
            }
        }

        await dbContext.Receipts.Where(r => r.PurchaseOrderId == id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.SupplierId, toSupplierId).SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await dbContext.SupplierReturns.Where(r => r.PurchaseOrderId == id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.SupplierId, toSupplierId).SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return moved;
    }

    public async Task<IReadOnlyList<PurchaseOrderLine>> LastOrderedLinesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from line in dbContext.Set<PurchaseOrderLine>()
                join order in dbContext.PurchaseOrders on line.PurchaseOrderId equals order.Id
                where order.Status != PurchaseOrderStatus.Cancelled && order.Status != PurchaseOrderStatus.Declined && line.UomFactor > 0m && line.UnitPrice > 0m
                      && (line.IsDiscountPercent ? line.Discount < 100m : line.Discount < line.UnitPrice)
                select new { Line = line, order.OrderedOn, OrderId = order.Id })
            .GroupBy(x => x.Line.ItemId)
            .Select(byItem => byItem.OrderByDescending(x => x.OrderedOn).ThenByDescending(x => x.OrderId).ThenByDescending(x => x.Line.SortOrder)
                .Select(x => x.Line).First())
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }
}

/// <summary>The returns to suppliers, each written whole with its lines.</summary>
public sealed class SupplierReturnRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : ISupplierReturnRepository
{
    public async Task<IReadOnlyList<SupplierReturn>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SupplierReturns.AsNoTracking().OrderByDescending(r => r.ReturnedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<SupplierReturn?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.SupplierReturns.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<IReadOnlyList<SupplierReturn>> OfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.SupplierReturns.AsNoTracking().Include(r => r.Lines).Where(r => r.PurchaseOrderId == purchaseOrderId)
            .OrderBy(r => r.ReturnedOn).ThenBy(r => r.Id).ToListAsync(cancellationToken);
        foreach (var supplierReturn in found)
        {
            supplierReturn.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        }

        return found;
    }

    public async Task<IReadOnlyDictionary<int, decimal>> ReturnedWithNoOrderAsync(IReadOnlyCollection<int> lotIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from line in dbContext.Set<SupplierReturnLine>().AsNoTracking()
                join supplierReturn in dbContext.SupplierReturns on line.SupplierReturnId equals supplierReturn.Id
                where supplierReturn.Status == ReceiptStatus.Posted && line.ReceiptLineId == null && lotIds.Contains(line.LotId)
                group line.Quantity by line.LotId into byLot
                select new { LotId = byLot.Key, Quantity = byLot.Sum() })
            .ToDictionaryAsync(l => l.LotId, l => l.Quantity, cancellationToken);
    }

    public async Task<int> SaveAsync(SupplierReturn supplierReturn, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        supplierReturn.UpdatedAt = dbContext.LocalNow();
        var lines = supplierReturn.Lines;
        supplierReturn.Lines = [];
        if (supplierReturn.Id == 0)
        {
            dbContext.SupplierReturns.Add(supplierReturn);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.SupplierReturns.Update(supplierReturn);
            await dbContext.Set<SupplierReturnLine>().Where(l => l.SupplierReturnId == supplierReturn.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var line in lines)
        {
            line.Id = 0;
            line.SupplierReturnId = supplierReturn.Id;
            dbContext.Add(line);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        supplierReturn.Lines = lines;
        return supplierReturn.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.SupplierReturns.Where(r => r.Id == id && r.Status == ReceiptStatus.Draft).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task VoidAsync(int id, int userId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = dbContext.LocalNow();
        await dbContext.SupplierReturns.Where(r => r.Id == id && r.Status == ReceiptStatus.Posted).ExecuteUpdateAsync(
            set => set.SetProperty(r => r.Status, ReceiptStatus.Voided).SetProperty(r => r.VoidedByUserId, userId).SetProperty(r => r.VoidedAt, now).SetProperty(r => r.UpdatedAt, now),
            cancellationToken);
    }
}
