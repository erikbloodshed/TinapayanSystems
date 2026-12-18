using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// Save settling the order's tabs with stock (docs/adr/0045), for IPurchaseOrderStockEditor, in its transaction with the
/// order's row taken: what the tab now says is compared with what it said when last saved, line by line, and the difference
/// is posted under the order's own number (FormNumbers.PurchaseOrders) — a line added or raised brings that much in, one
/// taken off or lowered reverses it, and one whose lot or place changed is reversed where it was and posted where it now
/// is. The movements stay append-only (docs/adr/0022): a correction is new movements, never an edited one. StockPoster
/// refuses a level below 0, so stock that has gone can't be taken back; what comes in is posted before what goes out, so a
/// delivery moved from one place to another doesn't ask for stock that's about to arrive.
/// </summary>
internal sealed class PurchaseOrderStockSettling(IPurchaseOrderStockRepository lines, IStockPoster stock)
{
    private const string CorrectedText = "What came in was corrected";
    private const string ReturnCorrectedText = "What went back was corrected";

    /// <summary>
    /// Settles the Receive tab, <paramref name="typed"/> normalized and lotted; the items whose stock moved. A line taken
    /// off whose goods have gone back is refused: its return goes with it.
    /// </summary>
    public async Task<IReadOnlyList<int>> SettleReceivedAsync(
        PurchaseOrder order, IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed, IReadOnlyList<ReturnedLine> returned, int userId,
        CancellationToken cancellationToken)
    {
        var was = stored.ToDictionary(l => l.Id);
        var kept = typed.Where(l => l.Id != 0).Select(l => l.Id).ToHashSet();
        var gone = stored.Where(l => !kept.Contains(l.Id)).ToList();
        if (gone.FirstOrDefault(g => returned.Any(r => r.ReceivedLineId == g.Id)) is { } back)
        {
            throw new BusinessRuleException(
                $"Some of what came on line {back.SortOrder} has gone back to the supplier: take its line off the Return tab too, in this save.");
        }

        List<StockPosting> postings = [];
        foreach (var line in typed)
        {
            var before = line.Id != 0 && was.TryGetValue(line.Id, out var found) ? found : null;
            if (before is null)
            {
                Came(postings, order, line, line.StandardQuantity, true);
            }
            else if (IsSameStock(before, line))
            {
                var difference = line.StandardQuantity - before.StandardQuantity;
                if (difference != 0m)
                {
                    Came(postings, order, line, Math.Abs(difference), difference > 0m);
                }
            }
            else
            {
                Came(postings, order, before, before.StandardQuantity, false);
                Came(postings, order, line, line.StandardQuantity, true);
            }
        }

        foreach (var line in gone)
        {
            Came(postings, order, line, line.StandardQuantity, false);
        }

        await lines.SaveReceivedAsync(order.Id, typed, cancellationToken);
        await stock.PostAsync(InBeforeOut(postings), userId, cancellationToken);
        if (postings.Where(p => p.To is not null).Select(p => p.ItemId).Distinct().ToList() is { Count: > 0 } came)
        {
            await lines.SetLastSupplierAsync(came, cancellationToken);
        }

        return [.. postings.Select(p => p.ItemId).Distinct()];
    }

    /// <summary>Settles the Return tab, <paramref name="typed"/> normalized; the items whose stock moved.</summary>
    public async Task<IReadOnlyList<int>> SettleReturnedAsync(
        PurchaseOrder order, IReadOnlyList<ReturnedLine> stored, IReadOnlyList<ReturnedLine> typed, int userId, CancellationToken cancellationToken)
    {
        var was = stored.ToDictionary(l => l.Id);
        var kept = typed.Where(l => l.Id != 0).Select(l => l.Id).ToHashSet();
        List<StockPosting> postings = [];
        foreach (var line in typed)
        {
            var before = line.Id != 0 && was.TryGetValue(line.Id, out var found) ? found : null;
            if (before is null)
            {
                Went(postings, order, line, line.Quantity, true);
            }
            else if (IsSameStock(before, line))
            {
                var difference = line.Quantity - before.Quantity;
                if (difference != 0m)
                {
                    Went(postings, order, line, Math.Abs(difference), difference > 0m);
                }
            }
            else
            {
                Went(postings, order, before, before.Quantity, false);
                Went(postings, order, line, line.Quantity, true);
            }
        }

        foreach (var line in stored.Where(l => !kept.Contains(l.Id)))
        {
            Went(postings, order, line, line.Quantity, false);
        }

        await lines.SaveReturnedAsync(order.Id, typed, cancellationToken);
        await stock.PostAsync(InBeforeOut(postings), userId, cancellationToken);
        return [.. postings.Select(p => p.ItemId).Distinct()];
    }

    // Goods coming in on the order, or a reversal taking back what a line said came.
    private static void Came(List<StockPosting> postings, PurchaseOrder order, ReceivedLine line, decimal quantity, bool into)
    {
        var place = new StockPlace(line.LocationId, line.Sublocation);
        postings.Add(new StockPosting(
            StockMovementType.Receipt, line.ItemId, line.LotId, quantity, into ? null : place, into ? place : null,
            FormNumbers.PurchaseOrders, order.Id, order.Number!, Remarks: into ? null : CorrectedText));
    }

    // Goods going back to the supplier, or a reversal putting back what a line said went.
    private static void Went(List<StockPosting> postings, PurchaseOrder order, ReturnedLine line, decimal quantity, bool back)
    {
        var place = new StockPlace(line.LocationId, line.Sublocation);
        postings.Add(new StockPosting(
            StockMovementType.SupplierReturn, line.ItemId, line.LotId, quantity, back ? place : null, back ? null : place,
            FormNumbers.PurchaseOrders, order.Id, order.Number!, Remarks: back ? line.Reason : ReturnCorrectedText));
    }

    // Whether a line still moves the same item, lot and place, so only the difference in quantity is posted.
    private static bool IsSameStock(ReceivedLine before, ReceivedLine now) =>
        (before.ItemId, before.LotId, before.LocationId) == (now.ItemId, now.LotId, now.LocationId)
        && string.Equals(before.Sublocation, now.Sublocation, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc cref="IsSameStock(ReceivedLine, ReceivedLine)"/>
    private static bool IsSameStock(ReturnedLine before, ReturnedLine now) =>
        (before.ItemId, before.LotId, before.LocationId) == (now.ItemId, now.LotId, now.LocationId)
        && string.Equals(before.Sublocation, now.Sublocation, StringComparison.OrdinalIgnoreCase);

    // What comes into a place first, then what leaves one: a save that moves a delivery, or swaps two lines' places, then
    // never asks for stock that this same save brings in.
    private static List<StockPosting> InBeforeOut(List<StockPosting> postings) =>
        [.. postings.Where(p => p.To is not null), .. postings.Where(p => p.To is null)];
}
