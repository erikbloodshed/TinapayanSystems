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
/// The purchase orders; a save keeps each line's id, which a received line refers to. An order is read at the step it's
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

        // A lot another order brought in too stays whose it was: the order's goods are only part of it. A line that brought
        // no stock in (docs/adr/0047) has no lot, and is left out: a null in NOT IN would match no lot at all.
        var lotIds = dbContext.ReceivedLines.Where(l => l.PurchaseOrderId == id && l.LotId != null).Select(l => l.LotId);
        var shared = dbContext.ReceivedLines.Where(l => l.PurchaseOrderId != id && l.LotId != null).Select(l => l.LotId);
        await dbContext.StockLots.Where(l => lotIds.Contains(l.Id) && !shared.Contains(l.Id) && l.SupplierId == fromSupplierId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.SupplierId, toSupplierId), cancellationToken);

        // An item's last supplier, set as goods come in on an order (docs/adr/0045), moves while the order's line is the
        // latest of the item to have come in: one on another order set it since if it isn't.
        List<int> moved = [];
        var itemIds = await dbContext.ReceivedLines.Where(l => l.PurchaseOrderId == id).Select(l => l.ItemId).Distinct().ToListAsync(cancellationToken);
        foreach (var itemId in itemIds)
        {
            var latestOrder = await dbContext.ReceivedLines.Where(l => l.ItemId == itemId)
                .OrderByDescending(l => l.ReceivedOn).ThenByDescending(l => l.Id)
                .Select(l => l.PurchaseOrderId)
                .FirstOrDefaultAsync(cancellationToken);
            if (latestOrder == id
                && await dbContext.Items.Where(i => i.Id == itemId && i.LastSupplierId == fromSupplierId)
                    .ExecuteUpdateAsync(set => set.SetProperty(i => i.LastSupplierId, toSupplierId), cancellationToken) > 0)
            {
                moved.Add(itemId);
            }
        }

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

/// <summary>
/// What came in on the purchase orders and what went back (docs/adr/0045): lines of the order, written whole with it, each
/// keeping the id it was saved with, so what goes back and the stock movements can name it.
/// </summary>
public sealed class PurchaseOrderStockRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IPurchaseOrderStockRepository
{
    public async Task<IReadOnlyList<ReceivedLine>> ReceivedOfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ReceivedLines.AsNoTracking().Where(l => l.PurchaseOrderId == purchaseOrderId)
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReturnedLine>> ReturnedOfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ReturnedLines.AsNoTracking().Where(l => l.PurchaseOrderId == purchaseOrderId)
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Id).ToListAsync(cancellationToken);
    }

    public async Task SaveReceivedAsync(int purchaseOrderId, IReadOnlyList<ReceivedLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var kept = lines.Where(l => l.Id != 0).Select(l => l.Id).ToList();
        await dbContext.ReceivedLines.Where(l => l.PurchaseOrderId == purchaseOrderId && !kept.Contains(l.Id)).ExecuteDeleteAsync(cancellationToken);
        foreach (var line in lines)
        {
            line.PurchaseOrderId = purchaseOrderId;
            if (line.Id == 0)
            {
                dbContext.ReceivedLines.Add(line);
            }
            else
            {
                dbContext.ReceivedLines.Update(line);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveReturnedAsync(int purchaseOrderId, IReadOnlyList<ReturnedLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var kept = lines.Where(l => l.Id != 0).Select(l => l.Id).ToList();
        await dbContext.ReturnedLines.Where(l => l.PurchaseOrderId == purchaseOrderId && !kept.Contains(l.Id)).ExecuteDeleteAsync(cancellationToken);
        foreach (var line in lines)
        {
            line.PurchaseOrderId = purchaseOrderId;
            if (line.Id == 0)
            {
                dbContext.ReturnedLines.Add(line);
            }
            else
            {
                dbContext.ReturnedLines.Update(line);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SetLastSupplierAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken)
    {
        int[] ids = [.. itemIds.Distinct()];
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        foreach (var itemId in ids)
        {
            // The supplier of the item's latest delivery (by day, then by the row saved last), as MoveToSupplierAsync reads it.
            // The order matters after the join, not before it: a join takes the rows an ordered subquery gives in no
            // order of its own, and the first of those is any of them.
            var latest = await (
                from line in dbContext.ReceivedLines
                where line.ItemId == itemId
                join order in dbContext.PurchaseOrders on line.PurchaseOrderId equals order.Id
                orderby line.ReceivedOn descending, line.Id descending
                select (int?)order.SupplierId).FirstOrDefaultAsync(cancellationToken);
            if (latest is { } supplierId)
            {
                await dbContext.Items.Where(i => i.Id == itemId)
                    .ExecuteUpdateAsync(set => set.SetProperty(i => i.LastSupplierId, supplierId), cancellationToken);
            }
        }
    }

    public async Task SetLinePricesAsync(IReadOnlyList<(int LineId, decimal UnitPrice)> prices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prices);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        foreach (var (lineId, unitPrice) in prices)
        {
            await dbContext.ReceivedLines.Where(l => l.Id == lineId)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.UnitPrice, unitPrice), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
