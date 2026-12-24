using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>The material transfers (docs/adr/0050); a save keeps each line's id, which a return's line refers to.</summary>
public sealed class MaterialTransferRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IMaterialTransferRepository
{
    public async Task<IReadOnlyList<MaterialTransfer>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var transfers = await dbContext.MaterialTransfers.AsNoTracking()
            .OrderByDescending(t => t.TransferredOn).ThenByDescending(t => t.Id).ToListAsync(cancellationToken);
        var drafts = transfers.Where(t => t.Status == MaterialTransferStatus.Draft).ToDictionary(t => t.Id);
        var lines = await dbContext.Set<IssuedLine>().AsNoTracking().Where(l => drafts.Keys.Contains(l.MaterialTransferId)).ToListAsync(cancellationToken);
        lines.ForEach(l => drafts[l.MaterialTransferId].Lines.Add(l));
        return transfers;
    }

    public async Task<MaterialTransfer?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.MaterialTransfers.AsNoTracking().Include(t => t.Lines).SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<int> SaveAsync(MaterialTransfer transfer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        transfer.UpdatedAt = dbContext.LocalNow();
        if (transfer.Id == 0)
        {
            foreach (var line in transfer.Lines)
            {
                line.Id = 0;
            }

            dbContext.MaterialTransfers.Add(transfer);
        }
        else
        {
            var kept = transfer.Lines.Where(l => l.Id != 0).Select(l => l.Id).ToList();
            await dbContext.Set<IssuedLine>().Where(l => l.MaterialTransferId == transfer.Id && !kept.Contains(l.Id)).ExecuteDeleteAsync(cancellationToken);
            foreach (var line in transfer.Lines)
            {
                line.MaterialTransferId = transfer.Id;
            }

            dbContext.MaterialTransfers.Update(transfer);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return transfer.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.MaterialTransfers.Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task LockAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM material_transfers WHERE id = {id} FOR UPDATE", cancellationToken);
    }
}

/// <summary>The returns, to a supplier and to storage (docs/adr/0050).</summary>
public sealed class StockReturnRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockReturnRepository
{
    public async Task<IReadOnlyList<StockReturn>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var returns = await dbContext.StockReturns.AsNoTracking()
            .OrderByDescending(r => r.ReturnedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
        var drafts = returns.Where(r => r.Status == ReturnStatus.Draft).ToDictionary(r => r.Id);
        var lines = await dbContext.Set<StockReturnLine>().AsNoTracking().Where(l => drafts.Keys.Contains(l.StockReturnId)).ToListAsync(cancellationToken);
        lines.ForEach(l => drafts[l.StockReturnId].Lines.Add(l));
        return returns;
    }

    public async Task<StockReturn?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.StockReturns.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<int> SaveAsync(StockReturn stockReturn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stockReturn);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        stockReturn.UpdatedAt = dbContext.LocalNow();
        if (stockReturn.Id == 0)
        {
            foreach (var line in stockReturn.Lines)
            {
                line.Id = 0;
            }

            dbContext.StockReturns.Add(stockReturn);
        }
        else
        {
            var kept = stockReturn.Lines.Where(l => l.Id != 0).Select(l => l.Id).ToList();
            await dbContext.Set<StockReturnLine>().Where(l => l.StockReturnId == stockReturn.Id && !kept.Contains(l.Id)).ExecuteDeleteAsync(cancellationToken);
            foreach (var line in stockReturn.Lines)
            {
                line.StockReturnId = stockReturn.Id;
            }

            dbContext.StockReturns.Update(stockReturn);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return stockReturn.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.StockReturns.Where(r => r.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task LockAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM stock_returns WHERE id = {id} FOR UPDATE", cancellationToken);
    }

    public async Task<IReadOnlyList<ReturnedAgainst>> AgainstAsync(
        ReturnDirection direction, IReadOnlyCollection<int> sourceLineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceLineIds);
        if (sourceLineIds.Count == 0)
        {
            return [];
        }

        var ids = sourceLineIds.ToList();
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var settled =
            from line in dbContext.Set<StockReturnLine>()
            join stockReturn in dbContext.StockReturns on line.StockReturnId equals stockReturn.Id
            select new { line, stockReturn };
        var rows = direction == ReturnDirection.ToSupplier
            ? await settled.Where(r => r.line.ReceivedLineId != null && ids.Contains(r.line.ReceivedLineId.Value))
                .GroupBy(r => new { Source = r.line.ReceivedLineId!.Value, r.stockReturn.Id, r.stockReturn.Number })
                .Select(g => new ReturnedAgainst(g.Key.Source, g.Key.Id, g.Key.Number, g.Sum(r => r.line.SettledStandardQuantity)))
                .ToListAsync(cancellationToken)
            : await settled.Where(r => r.line.IssuedLineId != null && ids.Contains(r.line.IssuedLineId.Value))
                .GroupBy(r => new { Source = r.line.IssuedLineId!.Value, r.stockReturn.Id, r.stockReturn.Number })
                .Select(g => new ReturnedAgainst(g.Key.Source, g.Key.Id, g.Key.Number, g.Sum(r => r.line.SettledStandardQuantity)))
                .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<IReadOnlyList<ReturnSource>> ReceivedFromAsync(int supplierId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from line in dbContext.ReceivedLines
                join order in dbContext.PurchaseOrders on line.PurchaseOrderId equals order.Id
                where order.SupplierId == supplierId && line.BringsStock
                orderby line.ReceivedOn, order.Id, line.SortOrder
                select new ReturnSource(
                    line.Id, order.Id, order.Number ?? string.Empty, line.ItemId, line.LocationId, line.Sublocation, line.BringsStock,
                    line.StandardQuantity, line.ReceivedOn))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReturnSource>> IssuedToAsync(int departmentId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from line in dbContext.Set<IssuedLine>()
                join transfer in dbContext.MaterialTransfers on line.MaterialTransferId equals transfer.Id
                // A line taken off a reopened transfer still holds what it took until the next Transfer puts it back.
                where transfer.DepartmentId == departmentId && line.SettledBringsStock && line.SettledItemId != null && line.SettledStandardQuantity > 0m
                orderby line.IssuedOn, transfer.Id, line.SortOrder
                select new ReturnSource(
                    line.Id, transfer.Id, transfer.Number, line.SettledItemId!.Value, line.SettledLocationId!.Value, line.SettledSublocation,
                    line.SettledBringsStock, line.SettledStandardQuantity, line.IssuedOn))
            .ToListAsync(cancellationToken);
    }

    public async Task RecountReturnedAsync(IReadOnlyCollection<int> purchaseOrderIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(purchaseOrderIds);
        if (purchaseOrderIds.Count == 0)
        {
            return;
        }

        var ids = purchaseOrderIds.ToList();
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Set<PurchaseOrderLine>()
            .Where(l => ids.Contains(l.PurchaseOrderId))
            .ExecuteUpdateAsync(
                set => set.SetProperty(
                    l => l.ReturnedStandardQuantity,
                    l => (from returned in dbContext.Set<StockReturnLine>()
                          join received in dbContext.ReceivedLines on returned.ReceivedLineId equals received.Id
                          where received.PurchaseOrderLineId == l.Id && returned.SettledItemId != null
                          select (decimal?)returned.SettledStandardQuantity).Sum() ?? 0m),
                cancellationToken);
    }
}
