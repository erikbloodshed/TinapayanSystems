using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>Stock as the screens read it: an item's lots by place, and its movements.</summary>
public sealed class StockReads(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockReads
{
    public async Task<IReadOnlyList<LotAtPlace>> LotsOfAsync(int itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from level in dbContext.StockLevels.AsNoTracking()
                join lot in dbContext.StockLots on level.LotId equals lot.Id
                join location in dbContext.Locations on level.LocationId equals location.Id
                where level.ItemId == itemId && level.Quantity > 0
                orderby lot.ExpiryDate, lot.ReceivedOn, location.Name, level.Sublocation
                select new LotAtPlace(level.ItemId, lot.Id, lot.LotNumber, lot.ExpiryDate, lot.ReceivedOn, location.Id, location.Name, level.Sublocation, level.Quantity))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LotAtPlace>> AllLotsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await (
                from level in dbContext.StockLevels.AsNoTracking()
                join lot in dbContext.StockLots on level.LotId equals lot.Id
                join location in dbContext.Locations on level.LocationId equals location.Id
                where level.Quantity > 0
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

        // The order each RR and RTV was made on, which the stock card opens for it.
        var receiptIds = rows.Where(r => r.FormType == FormNumbers.Receipts).Select(r => r.FormId).Distinct().ToList();
        var returnIds = rows.Where(r => r.FormType == FormNumbers.SupplierReturns).Select(r => r.FormId).Distinct().ToList();
        var receiptOrders = await dbContext.Receipts.AsNoTracking().Where(r => receiptIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.PurchaseOrderId, cancellationToken);
        var returnOrders = await dbContext.SupplierReturns.AsNoTracking().Where(r => returnIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.PurchaseOrderId, cancellationToken);
        return [.. rows.Select(r => new ItemMovement(
            r.Id, r.OccurredAt, r.Type, r.LotNumber, r.Quantity, Place(r.From, r.FromSublocation), Place(r.To, r.ToSublocation),
            r.FormType, r.FormId, r.FormNumber, r.Department, r.FullName,
            r.FormType switch
            {
                FormNumbers.Receipts => receiptOrders.GetValueOrDefault(r.FormId),
                FormNumbers.SupplierReturns => returnOrders.GetValueOrDefault(r.FormId),
                _ => null,
            }))];
    }

    public async Task<bool> HasMovementsAsync(int itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockMovements.AnyAsync(m => m.ItemId == itemId, cancellationToken);
    }

    public async Task<bool> HoldsStockAsync(int locationId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockLevels.AnyAsync(l => l.LocationId == locationId && l.Quantity > 0, cancellationToken);
    }

    private static string? Place(string? location, string? sublocation) =>
        location is null ? null : string.IsNullOrEmpty(sublocation) ? location : $"{location}/{sublocation}";
}

/// <summary>The receiving reports, each written whole with its lines in the use case's transaction.</summary>
public sealed class ReceiptRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IReceiptRepository
{
    public async Task<IReadOnlyList<Receipt>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Receipts.AsNoTracking().OrderByDescending(r => r.ReceivedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<Receipt?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var receipt = await dbContext.Receipts.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        receipt?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return receipt;
    }

    public async Task<int> SaveAsync(Receipt receipt, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        receipt.UpdatedAt = dbContext.LocalNow();
        var lines = receipt.Lines;
        receipt.Lines = [];
        if (receipt.Id == 0)
        {
            dbContext.Receipts.Add(receipt);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.Receipts.Update(receipt);
            await dbContext.Set<ReceiptLine>().Where(l => l.ReceiptId == receipt.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var line in lines)
        {
            line.Id = 0;
            line.ReceiptId = receipt.Id;
            dbContext.Add(line);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        receipt.Lines = lines;
        return receipt.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Receipts.Where(r => r.Id == id && r.Status == ReceiptStatus.Draft).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task VoidAsync(int id, int userId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = dbContext.LocalNow();
        await dbContext.Receipts.Where(r => r.Id == id && r.Status == ReceiptStatus.Posted).ExecuteUpdateAsync(
            set => set.SetProperty(r => r.Status, ReceiptStatus.Voided).SetProperty(r => r.VoidedByUserId, userId).SetProperty(r => r.VoidedAt, now).SetProperty(r => r.UpdatedAt, now),
            cancellationToken);
    }

    public async Task SetLinePricesAsync(IReadOnlyList<(int LineId, decimal UnitPrice)> prices, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var posted = dbContext.Receipts.Where(r => r.Status == ReceiptStatus.Posted);
        foreach (var (lineId, unitPrice) in prices)
        {
            await dbContext.Set<ReceiptLine>()
                .Where(l => l.Id == lineId && posted.Any(r => r.Id == l.ReceiptId))
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.UnitPrice, unitPrice), cancellationToken);
        }

        int[] lineIds = [.. prices.Select(p => p.LineId)];
        var now = dbContext.LocalNow();
        await posted.Where(r => r.Lines.Any(l => lineIds.Contains(l.Id)))
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> ReleaseOrderLinesAsync(IReadOnlyCollection<int> orderLineIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        int[] ids = [.. orderLineIds];
        var voided = dbContext.Receipts.Where(r => r.Status == ReceiptStatus.Voided);
        var lines = dbContext.Set<ReceiptLine>()
            .Where(l => l.PurchaseOrderLineId != null && ids.Contains(l.PurchaseOrderLineId.Value) && voided.Any(r => r.Id == l.ReceiptId));
        var receiptIds = await lines.Select(l => l.ReceiptId).Distinct().ToListAsync(cancellationToken);
        await lines.ExecuteUpdateAsync(set => set.SetProperty(l => l.PurchaseOrderLineId, (int?)null), cancellationToken);
        var now = dbContext.LocalNow();
        await dbContext.Receipts.Where(r => receiptIds.Contains(r.Id)).ExecuteUpdateAsync(set => set.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return receiptIds;
    }

    public async Task<IReadOnlyList<Receipt>> OfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var receipts = await dbContext.Receipts.AsNoTracking().Include(r => r.Lines).Where(r => r.PurchaseOrderId == purchaseOrderId)
            .OrderBy(r => r.ReceivedOn).ThenBy(r => r.Id).ToListAsync(cancellationToken);
        foreach (var receipt in receipts)
        {
            receipt.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        }

        return receipts;
    }

    public async Task SetLineLotsAsync(IReadOnlyList<(int LineId, int LotId, string LotNumber)> lots, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        foreach (var (lineId, lotId, lotNumber) in lots)
        {
            await dbContext.Set<ReceiptLine>().Where(l => l.Id == lineId)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.LotId, lotId).SetProperty(l => l.LotNumber, lotNumber), cancellationToken);
        }
    }

    public async Task SetLastSupplierAsync(IEnumerable<int> itemIds, int supplierId, CancellationToken cancellationToken)
    {
        int[] ids = [.. itemIds.Distinct()];
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Items.Where(i => ids.Contains(i.Id)).ExecuteUpdateAsync(set => set.SetProperty(i => i.LastSupplierId, supplierId), cancellationToken);
    }
}
