using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>The wastage reports and adjustments; a save writes an adjustment's lines anew.</summary>
public sealed class StockAdjustmentRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockAdjustmentRepository
{
    public async Task LockAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM stock_adjustments WHERE id = {id} FOR UPDATE", cancellationToken);
    }

    public async Task<IReadOnlyList<StockAdjustment>> ListAsync(AdjustmentKind kind, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockAdjustments.AsNoTracking().Where(f => f.Kind == kind)
            .OrderByDescending(f => f.AdjustedOn).ThenByDescending(f => f.Id).ToListAsync(cancellationToken);
    }

    public async Task<StockAdjustment?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.StockAdjustments.AsNoTracking().Include(f => f.Lines).SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<int> SaveAsync(StockAdjustment adjustment, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        adjustment.UpdatedAt = dbContext.LocalNow();
        var lines = adjustment.Lines;
        adjustment.Lines = [];
        if (adjustment.Id == 0)
        {
            dbContext.StockAdjustments.Add(adjustment);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.StockAdjustments.Update(adjustment);
            await dbContext.Set<StockAdjustmentLine>().Where(l => l.StockAdjustmentId == adjustment.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var line in lines)
        {
            line.Id = 0;
            line.StockAdjustmentId = adjustment.Id;
            dbContext.Add(line);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        adjustment.Lines = lines;
        return adjustment.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.StockAdjustments.Where(f => f.Id == id && f.Status == AdjustmentStatus.Draft && f.Number == null).ExecuteDeleteAsync(cancellationToken);
    }
}

/// <summary>The count sheets; a save writes a sheet's lines anew.</summary>
public sealed class CountSheetRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : ICountSheetRepository
{
    public async Task<IReadOnlyList<CountSheet>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.CountSheets.AsNoTracking().OrderByDescending(f => f.CountedOn).ThenByDescending(f => f.Id).ToListAsync(cancellationToken);
    }

    public async Task<CountSheet?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.CountSheets.AsNoTracking().Include(f => f.Lines).SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<int> SaveAsync(CountSheet sheet, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        sheet.UpdatedAt = dbContext.LocalNow();
        var lines = sheet.Lines;
        sheet.Lines = [];
        if (sheet.Id == 0)
        {
            dbContext.CountSheets.Add(sheet);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.CountSheets.Update(sheet);
            await dbContext.Set<CountSheetLine>().Where(l => l.CountSheetId == sheet.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var line in lines)
        {
            line.Id = 0;
            line.CountSheetId = sheet.Id;
            dbContext.Add(line);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        sheet.Lines = lines;
        return sheet.Id;
    }

    public async Task<IReadOnlyList<CountPosted>> PostedAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var moved = await dbContext.StockMovements.AsNoTracking()
            .Where(m => m.FormType == FormNumbers.CountSheets && m.FormId == id)
            .Select(m => new CountPosted(
                m.ItemId, (m.ToLocationId ?? m.FromLocationId)!.Value, (m.ToSublocation ?? m.FromSublocation) ?? string.Empty,
                m.ToLocationId == null ? -m.Quantity : m.Quantity))
            .ToListAsync(cancellationToken);
        return
        [
            .. moved.GroupBy(m => (m.ItemId, m.LocationId, m.Sublocation.ToUpperInvariant()))
                .Select(g => g.First() with { Quantity = g.Sum(m => m.Quantity) })
                .Where(p => p.Quantity != 0m),
        ];
    }
}

/// <summary>The stock transfers; a save writes a transfer's lines anew.</summary>
public sealed class StockTransferRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStockTransferRepository
{
    public async Task<IReadOnlyList<StockTransfer>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockTransfers.AsNoTracking().OrderByDescending(f => f.TransferredOn).ThenByDescending(f => f.Id).ToListAsync(cancellationToken);
    }

    public async Task<StockTransfer?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.StockTransfers.AsNoTracking().Include(f => f.Lines).SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<int> SaveAsync(StockTransfer transfer, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        transfer.UpdatedAt = dbContext.LocalNow();
        var lines = transfer.Lines;
        transfer.Lines = [];
        if (transfer.Id == 0)
        {
            dbContext.StockTransfers.Add(transfer);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.StockTransfers.Update(transfer);
            await dbContext.Set<StockTransferLine>().Where(l => l.StockTransferId == transfer.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var line in lines)
        {
            line.Id = 0;
            line.StockTransferId = transfer.Id;
            dbContext.Add(line);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        transfer.Lines = lines;
        return transfer.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.StockTransfers.Where(f => f.Id == id && f.Status == ReceiptStatus.Draft).ExecuteDeleteAsync(cancellationToken);
    }
}
