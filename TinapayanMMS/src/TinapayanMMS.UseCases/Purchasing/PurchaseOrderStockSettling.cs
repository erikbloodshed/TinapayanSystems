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
/// refuses a level below 0, so stock that has gone can't be taken back; both tabs' settling is planned first and posted
/// together by <see cref="PostAsync"/>, what comes in before what goes out, so neither a delivery moved from one place to
/// another nor one raised and partly sent back in the same save asks for stock that this same save brings in.
/// </summary>
internal sealed class PurchaseOrderStockSettling(IPurchaseOrderStockRepository lines, IStockPoster stock)
{
    private const string CorrectedText = "What came in was corrected";
    private const string ReturnCorrectedText = "What went back was corrected";

    /// <summary>
    /// Settles the Receive tab, <paramref name="typed"/> normalized and lotted: its rows saved, and the stock movements
    /// they ask for, which <see cref="PostAsync"/> posts. A line taken off, or lowered under what has gone back of it, is
    /// refused: its return goes with it.
    /// </summary>
    public async Task<IReadOnlyList<StockPosting>> SettleReceivedAsync(
        PurchaseOrder order, IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed, IReadOnlyList<ReturnedLine> returned,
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

        // Nor is a line lowered under what has gone back of it: the Return tab would send back more than ever came in.
        if (typed.FirstOrDefault(l => l.Id != 0 && l.StandardQuantity < returned.Where(r => r.ReceivedLineId == l.Id).Sum(r => r.Quantity)) is { } under)
        {
            throw new BusinessRuleException(
                $"Line {under.SortOrder} can't come down to less than what has gone back to the supplier of it: lower its lines on the Return tab first, in this save.");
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
        return postings;
    }

    /// <summary>
    /// Settles the Return tab, <paramref name="typed"/> normalized: its rows saved, and the stock movements they ask for,
    /// which <see cref="PostAsync"/> posts.
    /// </summary>
    public async Task<IReadOnlyList<StockPosting>> SettleReturnedAsync(
        PurchaseOrder order, IReadOnlyList<ReturnedLine> stored, IReadOnlyList<ReturnedLine> typed, CancellationToken cancellationToken)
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
        return postings;
    }

    /// <summary>
    /// Posts what both tabs' settling planned, in one go: what comes into a place before what leaves one, across the tabs
    /// together. The items whose stock moved. The suppliers of the items that came in follow (SetLastSupplierAsync).
    /// </summary>
    public async Task<IReadOnlyList<int>> PostAsync(IReadOnlyList<StockPosting> postings, int userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(postings);
        if (postings.Count == 0)
        {
            return [];
        }

        await stock.PostAsync(InBeforeOut([.. postings]), userId, cancellationToken);
        if (postings.Where(p => p is { To: not null, Type: StockMovementType.Receipt }).Select(p => p.ItemId).Distinct().ToList() is { Count: > 0 } came)
        {
            await lines.SetLastSupplierAsync(came, cancellationToken);
        }

        return [.. postings.Select(p => p.ItemId).Distinct()];
    }

    // Goods coming in on the order, or a reversal taking back what a line said came. A line with no lot, its item
    // non-stocked (docs/adr/0047), moves no stock either way.
    private static void Came(List<StockPosting> postings, PurchaseOrder order, ReceivedLine line, decimal quantity, bool into)
    {
        if (line.LotId is not { } lotId)
        {
            return;
        }

        var place = new StockPlace(line.LocationId, line.Sublocation);
        postings.Add(new StockPosting(
            StockMovementType.Receipt, line.ItemId, lotId, quantity, into ? null : place, into ? place : null,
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
    private static List<StockPosting> InBeforeOut(IReadOnlyList<StockPosting> postings) =>
        [.. postings.Where(p => p.To is not null), .. postings.Where(p => p.To is null)];
}
