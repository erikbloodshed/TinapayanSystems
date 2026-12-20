using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Infrastructure.Services;

/// <summary>
/// An item's records as its standard unit changes (docs/adr/0044), in the saving use case's transaction (it
/// joins it). Every figure is read and checked before anything is written; each line keeps its unit and the quantity typed,
/// and only its factor and its standard figures are multiplied, but a line of a draft receipt or requisition in the old
/// standard unit, which takes the new one, its quantity its standard quantity: the old one is none of the item's units now,
/// and a draft takes its units as they are. An order's line keeps it, and the factor it's converted to (PurchaseOrderRules:
/// its price is per that unit, and the order went to the supplier as it is). Its stock is StockPoster's
/// (docs/adr/0022); its own fields come converted with the item's save. Its suppliers' packs and prices per the standard
/// unit are converted here, as the form converted them, so the item's save finds them as they were and keeps the day each
/// was priced on (ItemRepository.SaveAsync): a price converted isn't a new price.
/// </summary>
public sealed class StandardUnitConversion(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStandardUnitConversion
{
    public async Task<bool> HasRecordsAsync(int itemId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockMovements.AnyAsync(m => m.ItemId == itemId, cancellationToken)
            || await dbContext.Set<PurchaseOrderLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.ReceivedLines.AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<RequisitionLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<ReleaseLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<StoresReturnLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<StockAdjustmentLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<CountSheetLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<StockTransferLine>().AnyAsync(l => l.ItemId == itemId, cancellationToken)
            || await dbContext.Set<IssuedLine>().AnyAsync(l => l.ItemId == itemId || l.SettledItemId == itemId, cancellationToken)
            || await dbContext.Set<StockReturnLine>().AnyAsync(l => l.ItemId == itemId || l.SettledItemId == itemId, cancellationToken);
    }

    public async Task ConvertAsync(StandardUnitChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM items WHERE id = {change.ItemId} FOR UPDATE", cancellationToken);
        UnitConversionRules.EnsureConverts(change, await StockFiguresAsync(dbContext, change.ItemId, cancellationToken));
        UnitConversionRules.EnsureConverts(change, await PurchasingFiguresAsync(dbContext, change.ItemId, cancellationToken));
        UnitConversionRules.EnsureConverts(change, await IssuingFiguresAsync(dbContext, change.ItemId, cancellationToken));
        UnitConversionRules.EnsureConverts(change, await StockControlFiguresAsync(dbContext, change.ItemId, cancellationToken));
        UnitConversionRules.EnsureConverts(change, await TransferFiguresAsync(dbContext, change.ItemId, cancellationToken));
        var catalog = await dbContext.Set<SupplierItem>().Where(s => s.ItemId == change.ItemId).ToListAsync(cancellationToken);
        UnitConversionRules.EnsureConverts(change, [.. catalog.Where(s => s.PackFactor is not null).Select(s => Factor(s.PackFactor!.Value, "as a supplier's pack"))]);

        var now = dbContext.LocalNow();
        await ConvertPurchasingAsync(dbContext, change.ItemId, change.PerOld, now, cancellationToken);
        await ConvertIssuingAsync(dbContext, change.ItemId, change.PerOld, now, cancellationToken);
        await ConvertStockControlAsync(dbContext, change.ItemId, change.PerOld, now, cancellationToken);
        await ConvertTransfersAsync(dbContext, change.ItemId, change.PerOld, now, cancellationToken);
        await TakeNewUnitOnDraftsAsync(dbContext, change, cancellationToken);
        await ConvertCatalogAsync(dbContext, catalog, change, cancellationToken);
        dbContext.ItemUnitChanges.Add(new ItemUnitChange
        {
            ItemId = change.ItemId, FromUnitId = change.FromUnitId, ToUnitId = change.ToUnitId, PerOld = change.PerOld, ChangedAt = now, ChangedByUserId = change.ByUserId,
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // The drafts' lines in the old standard unit, converted above, in the new: what's typed is then what's counted. A
    // material transfer's draft keeps what it moved, converted, so its next Transfer moves nothing for it.
    private static async Task TakeNewUnitOnDraftsAsync(TinapayanMMSDbContext dbContext, StandardUnitChange change, CancellationToken cancellationToken)
    {
        await dbContext.Set<IssuedLine>()
            .Where(l => l.ItemId == change.ItemId && l.UnitId == change.FromUnitId
                && dbContext.MaterialTransfers.Any(t => t.Id == l.MaterialTransferId && t.Status == MaterialTransferStatus.Draft))
            .ExecuteUpdateAsync(
                set => set.SetProperty(l => l.UnitId, change.ToUnitId).SetProperty(l => l.Quantity, l => l.StandardQuantity).SetProperty(l => l.UomFactor, 1m),
                cancellationToken);

        await dbContext.Set<RequisitionLine>()
            .Where(l => l.ItemId == change.ItemId && l.UnitId == change.FromUnitId
                && dbContext.Requisitions.Any(r => r.Id == l.RequisitionId && r.Status == RequisitionStatus.Draft))
            .ExecuteUpdateAsync(
                set => set.SetProperty(l => l.UnitId, change.ToUnitId).SetProperty(l => l.Quantity, l => l.StandardQuantity).SetProperty(l => l.UomFactor, 1m),
                cancellationToken);
    }

    // Each pack multiplied; a price per the standard unit (no pack, and the item bought in no unit of its own:
    // ItemRepository.SetLastPriceAsync) divided, rounded as every price rescaled is.
    private static async Task ConvertCatalogAsync(TinapayanMMSDbContext dbContext, List<SupplierItem> catalog, StandardUnitChange change, CancellationToken cancellationToken)
    {
        var boughtInItsOwn = await dbContext.Items.Where(i => i.Id == change.ItemId).Select(i => i.PurchasingUnitId != null).SingleAsync(cancellationToken);
        foreach (var entry in catalog)
        {
            if (entry.PackFactor is { } pack)
            {
                entry.PackFactor = pack * change.PerOld;
            }

            if (entry.PackUnitId is null && !boughtInItsOwn && entry.LastPrice is { } price)
            {
                entry.LastPrice = Math.Round(price / change.PerOld, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            }
        }
    }

    private static async Task<List<ConvertedFigure>> StockFiguresAsync(TinapayanMMSDbContext dbContext, int itemId, CancellationToken cancellationToken)
    {
        var levels = await dbContext.StockLevels.AsNoTracking().Where(l => l.ItemId == itemId).Select(l => l.Quantity).ToListAsync(cancellationToken);
        var movements = await dbContext.StockMovements.AsNoTracking().Where(m => m.ItemId == itemId)
            .Select(m => new { m.Quantity, m.FormNumber }).ToListAsync(cancellationToken);
        return [.. levels.Select(q => Quantity(q, "on hand")), .. movements.Select(m => Quantity(m.Quantity, $"moved by {m.FormNumber}"))];
    }

    private static async Task<List<ConvertedFigure>> PurchasingFiguresAsync(TinapayanMMSDbContext dbContext, int itemId, CancellationToken cancellationToken)
    {
        var orderLines = await (
                from l in dbContext.Set<PurchaseOrderLine>().AsNoTracking()
                where l.ItemId == itemId
                join o in dbContext.PurchaseOrders on l.PurchaseOrderId equals o.Id
                select new { l.UomFactor, l.StandardQuantity, l.ReceivedStandardQuantity, l.ReturnedStandardQuantity, o.Number })
            .ToListAsync(cancellationToken);
        var receivedLines = await (
                from l in dbContext.ReceivedLines.AsNoTracking()
                where l.ItemId == itemId
                join o in dbContext.PurchaseOrders on l.PurchaseOrderId equals o.Id
                select new { l.UomFactor, l.StandardQuantity, o.Number })
            .ToListAsync(cancellationToken);
        return
        [
            .. orderLines.SelectMany(l => new[]
            {
                Factor(l.UomFactor, On(l.Number, "purchase order")), Quantity(l.StandardQuantity, On(l.Number, "purchase order")),
                Quantity(l.ReceivedStandardQuantity, On(l.Number, "purchase order")), Quantity(l.ReturnedStandardQuantity, On(l.Number, "purchase order")),
            }),
            .. receivedLines.SelectMany(l => new[]
            {
                Factor(l.UomFactor, On(l.Number, "what came in")), Quantity(l.StandardQuantity, On(l.Number, "what came in")),
            }),
        ];
    }

    private static async Task<List<ConvertedFigure>> IssuingFiguresAsync(TinapayanMMSDbContext dbContext, int itemId, CancellationToken cancellationToken)
    {
        var requisitionLines = await (
                from l in dbContext.Set<RequisitionLine>().AsNoTracking()
                where l.ItemId == itemId
                join r in dbContext.Requisitions on l.RequisitionId equals r.Id
                select new { l.UomFactor, l.StandardQuantity, l.ReleasedStandardQuantity, r.Number })
            .ToListAsync(cancellationToken);
        var releaseLines = await (
                from l in dbContext.Set<ReleaseLine>().AsNoTracking()
                where l.ItemId == itemId
                join r in dbContext.Releases on l.ReleaseId equals r.Id
                select new { l.Quantity, r.Number })
            .ToListAsync(cancellationToken);
        var returnLines = await (
                from l in dbContext.Set<StoresReturnLine>().AsNoTracking()
                where l.ItemId == itemId
                join r in dbContext.StoresReturns on l.StoresReturnId equals r.Id
                select new { l.Quantity, r.Number })
            .ToListAsync(cancellationToken);
        return
        [
            .. requisitionLines.SelectMany(l => new[]
            {
                Factor(l.UomFactor, On(l.Number, "requisition")), Quantity(l.StandardQuantity, On(l.Number, "requisition")),
                Quantity(l.ReleasedStandardQuantity, On(l.Number, "requisition")),
            }),
            .. releaseLines.Select(l => Quantity(l.Quantity, On(l.Number, "release"))),
            .. returnLines.Select(l => Quantity(l.Quantity, On(l.Number, "return to stores"))),
        ];
    }

    private static async Task<List<ConvertedFigure>> StockControlFiguresAsync(TinapayanMMSDbContext dbContext, int itemId, CancellationToken cancellationToken)
    {
        var adjustmentLines = await (
                from l in dbContext.Set<StockAdjustmentLine>().AsNoTracking()
                where l.ItemId == itemId
                join a in dbContext.StockAdjustments on l.StockAdjustmentId equals a.Id
                select new { l.Before, l.Change, a.Number })
            .ToListAsync(cancellationToken);
        var countLines = await (
                from l in dbContext.Set<CountSheetLine>().AsNoTracking()
                where l.ItemId == itemId
                join c in dbContext.CountSheets on l.CountSheetId equals c.Id
                select new { l.Snapshot, l.Counted, c.Number })
            .ToListAsync(cancellationToken);
        var transferLines = await (
                from l in dbContext.Set<StockTransferLine>().AsNoTracking()
                where l.ItemId == itemId
                join t in dbContext.StockTransfers on l.StockTransferId equals t.Id
                select new { l.Quantity, t.Number })
            .ToListAsync(cancellationToken);
        return
        [
            .. adjustmentLines.SelectMany(l => new[] { Quantity(l.Before, On(l.Number, "adjustment")), Quantity(l.Change, On(l.Number, "adjustment")) }),
            .. countLines.SelectMany(l => new[] { l.Snapshot, l.Counted }.OfType<decimal>().Select(q => Quantity(q, On(l.Number, "count sheet")))),
            .. transferLines.Select(l => Quantity(l.Quantity, On(l.Number, "transfer"))),
        ];
    }

    private static async Task ConvertPurchasingAsync(TinapayanMMSDbContext dbContext, int itemId, decimal perOld, DateTime now, CancellationToken cancellationToken)
    {
        await dbContext.PurchaseOrders.Where(o => dbContext.Set<PurchaseOrderLine>().Any(l => l.PurchaseOrderId == o.Id && l.ItemId == itemId))
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.UpdatedAt, now), cancellationToken);
        await dbContext.Set<PurchaseOrderLine>().Where(l => l.ItemId == itemId).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.UomFactor, l => l.UomFactor * perOld)
                .SetProperty(l => l.StandardQuantity, l => l.StandardQuantity * perOld)
                .SetProperty(l => l.ReceivedStandardQuantity, l => l.ReceivedStandardQuantity * perOld)
                .SetProperty(l => l.ReturnedStandardQuantity, l => l.ReturnedStandardQuantity * perOld),
            cancellationToken);

        // The orders holding them are stamped as changed by their own lines above: a received line's order has one of the item.
        await dbContext.ReceivedLines.Where(l => l.ItemId == itemId).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.UomFactor, l => l.UomFactor * perOld)
                .SetProperty(l => l.StandardQuantity, l => l.StandardQuantity * perOld),
            cancellationToken);
    }

    private static async Task ConvertIssuingAsync(TinapayanMMSDbContext dbContext, int itemId, decimal perOld, DateTime now, CancellationToken cancellationToken)
    {
        await dbContext.Requisitions.Where(r => dbContext.Set<RequisitionLine>().Any(l => l.RequisitionId == r.Id && l.ItemId == itemId))
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await dbContext.Set<RequisitionLine>().Where(l => l.ItemId == itemId).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.UomFactor, l => l.UomFactor * perOld)
                .SetProperty(l => l.StandardQuantity, l => l.StandardQuantity * perOld)
                .SetProperty(l => l.ReleasedStandardQuantity, l => l.ReleasedStandardQuantity * perOld),
            cancellationToken);

        // A release is posted as it's made, so it has no saved time to move.
        await dbContext.Set<ReleaseLine>().Where(l => l.ItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Quantity, l => l.Quantity * perOld), cancellationToken);

        await dbContext.StoresReturns.Where(r => dbContext.Set<StoresReturnLine>().Any(l => l.StoresReturnId == r.Id && l.ItemId == itemId))
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await dbContext.Set<StoresReturnLine>().Where(l => l.ItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Quantity, l => l.Quantity * perOld), cancellationToken);
    }

    // A material transfer's and a return's lines (docs/adr/0050): what's typed of the item, and what was settled of it, each
    // by the item it names, so a Transfer or Return after the change moves only what changed.
    private static async Task<List<ConvertedFigure>> TransferFiguresAsync(TinapayanMMSDbContext dbContext, int itemId, CancellationToken cancellationToken)
    {
        var issued = await (
                from l in dbContext.Set<IssuedLine>().AsNoTracking()
                where l.ItemId == itemId || l.SettledItemId == itemId
                join t in dbContext.MaterialTransfers on l.MaterialTransferId equals t.Id
                select new { l.ItemId, l.UomFactor, l.StandardQuantity, l.SettledItemId, l.SettledStandardQuantity, t.Number })
            .ToListAsync(cancellationToken);
        var returned = await (
                from l in dbContext.Set<StockReturnLine>().AsNoTracking()
                where l.ItemId == itemId || l.SettledItemId == itemId
                join r in dbContext.StockReturns on l.StockReturnId equals r.Id
                select new { l.ItemId, l.StandardQuantity, l.SettledItemId, l.SettledStandardQuantity, r.Number })
            .ToListAsync(cancellationToken);
        return
        [
            .. issued.Where(l => l.ItemId == itemId)
                .SelectMany(l => new[] { Factor(l.UomFactor, On(l.Number, "material transfer")), Quantity(l.StandardQuantity, On(l.Number, "material transfer")) }),
            .. issued.Where(l => l.SettledItemId == itemId).Select(l => Quantity(l.SettledStandardQuantity, On(l.Number, "material transfer"))),
            .. returned.Where(l => l.ItemId == itemId).Select(l => Quantity(l.StandardQuantity, On(l.Number, "return"))),
            .. returned.Where(l => l.SettledItemId == itemId).Select(l => Quantity(l.SettledStandardQuantity, On(l.Number, "return"))),
        ];
    }

    private static async Task ConvertTransfersAsync(TinapayanMMSDbContext dbContext, int itemId, decimal perOld, DateTime now, CancellationToken cancellationToken)
    {
        await dbContext.MaterialTransfers
            .Where(t => dbContext.Set<IssuedLine>().Any(l => l.MaterialTransferId == t.Id && (l.ItemId == itemId || l.SettledItemId == itemId)))
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.UpdatedAt, now), cancellationToken);
        await dbContext.Set<IssuedLine>().Where(l => l.ItemId == itemId).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.UomFactor, l => l.UomFactor * perOld)
                .SetProperty(l => l.StandardQuantity, l => l.StandardQuantity * perOld),
            cancellationToken);
        await dbContext.Set<IssuedLine>().Where(l => l.SettledItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.SettledStandardQuantity, l => l.SettledStandardQuantity * perOld), cancellationToken);

        await dbContext.StockReturns
            .Where(r => dbContext.Set<StockReturnLine>().Any(l => l.StockReturnId == r.Id && (l.ItemId == itemId || l.SettledItemId == itemId)))
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        await dbContext.Set<StockReturnLine>().Where(l => l.ItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.StandardQuantity, l => l.StandardQuantity * perOld), cancellationToken);
        await dbContext.Set<StockReturnLine>().Where(l => l.SettledItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.SettledStandardQuantity, l => l.SettledStandardQuantity * perOld), cancellationToken);
    }

    private static async Task ConvertStockControlAsync(TinapayanMMSDbContext dbContext, int itemId, decimal perOld, DateTime now, CancellationToken cancellationToken)
    {
        await dbContext.StockAdjustments.Where(a => dbContext.Set<StockAdjustmentLine>().Any(l => l.StockAdjustmentId == a.Id && l.ItemId == itemId))
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.UpdatedAt, now), cancellationToken);
        await dbContext.Set<StockAdjustmentLine>().Where(l => l.ItemId == itemId).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.Before, l => l.Before * perOld)
                .SetProperty(l => l.Change, l => l.Change * perOld),
            cancellationToken);

        await dbContext.CountSheets.Where(c => dbContext.Set<CountSheetLine>().Any(l => l.CountSheetId == c.Id && l.ItemId == itemId))
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, now), cancellationToken);
        await dbContext.Set<CountSheetLine>().Where(l => l.ItemId == itemId).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.Snapshot, l => l.Snapshot * perOld)
                .SetProperty(l => l.Counted, l => l.Counted * perOld),
            cancellationToken);

        await dbContext.StockTransfers.Where(t => dbContext.Set<StockTransferLine>().Any(l => l.StockTransferId == t.Id && l.ItemId == itemId))
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.UpdatedAt, now), cancellationToken);
        await dbContext.Set<StockTransferLine>().Where(l => l.ItemId == itemId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.Quantity, l => l.Quantity * perOld), cancellationToken);
    }

    private static ConvertedFigure Quantity(decimal value, string where) => new(value, false, where);

    private static ConvertedFigure Factor(decimal value, string where) => new(value, true, where);

    // Where a figure is kept, as a refusal names it: the form's number, or what it is while it's a draft.
    private static string On(string? number, string form) => string.IsNullOrEmpty(number) ? $"on a draft {form}" : $"on {number}";
}
