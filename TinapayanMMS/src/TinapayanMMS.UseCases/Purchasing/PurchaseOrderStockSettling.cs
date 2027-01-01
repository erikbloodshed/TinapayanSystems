using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// Save settling the order's Receive tab with stock (docs/adr/0045), for IPurchaseOrderStockEditor, in its transaction with the
/// order's row taken: what the tab now says is compared with what it said when last saved, line by line, and the difference
/// is posted under the order's own number (FormNumbers.PurchaseOrders) — a line added or raised brings that much in, one
/// taken off or lowered reverses it, and one whose item or place changed is reversed where it was and posted where it now
/// is. The movements stay append-only (docs/adr/0022): a correction is new movements, never an edited one. StockPoster
/// refuses a level below 0, so stock that has gone can't be taken back; the settling is planned first and posted by
/// <see cref="PostAsync"/>, what comes in before what goes out, so a delivery moved from one place to another never asks
/// for stock that this same save brings in. What goes back to the supplier is a return's (docs/adr/0050).
/// </summary>
internal sealed class PurchaseOrderStockSettling(IPurchaseOrderStockRepository lines, IStockPoster stock)
{
    private const string CorrectedText = "What was received was corrected";

    /// <summary>
    /// Settles the Receive tab, <paramref name="typed"/> normalized and checked against the returns
    /// (StockReturnRules.EnsureReceivedKept): its rows saved, and the stock movements they ask for, which
    /// <see cref="PostAsync"/> posts.
    /// </summary>
    public async Task<IReadOnlyList<StockPosting>> SettleReceivedAsync(
        PurchaseOrder order, IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed, CancellationToken cancellationToken)
    {
        var was = stored.ToDictionary(l => l.Id);
        var kept = typed.Where(l => l.Id != 0).Select(l => l.Id).ToHashSet();
        var gone = stored.Where(l => !kept.Contains(l.Id)).ToList();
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
    /// Posts what the settling planned, in one go: what comes into a place before what leaves one. The items whose stock moved. The suppliers of the items that came in follow (SetLastSupplierAsync).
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

    // Goods coming in on the order, or a reversal taking back what a line said came. A line that brings no stock in, its
    // item non-stocked (docs/adr/0047), moves none either way.
    private static void Came(List<StockPosting> postings, PurchaseOrder order, ReceivedLine line, decimal quantity, bool into)
    {
        if (!line.BringsStock)
        {
            return;
        }

        var place = new StockPlace(line.LocationId, line.Sublocation);
        postings.Add(new StockPosting(
            StockMovementType.Receipt, line.ItemId, quantity, into ? null : place, into ? place : null,
            FormNumbers.PurchaseOrders, order.Id, order.Number!, Remarks: into ? null : CorrectedText));
    }

    // Whether a line still moves the same item at the same place, so only the difference in quantity is posted.
    private static bool IsSameStock(ReceivedLine before, ReceivedLine now) =>
        (before.ItemId, before.BringsStock, before.LocationId) == (now.ItemId, now.BringsStock, now.LocationId)
        && string.Equals(before.Sublocation, now.Sublocation, StringComparison.OrdinalIgnoreCase);

    // What comes into a place first, then what leaves one: a save that moves a delivery, or swaps two lines' places, then
    // never asks for stock that this same save brings in.
    private static List<StockPosting> InBeforeOut(IReadOnlyList<StockPosting> postings) =>
        [.. postings.Where(p => p.To is not null), .. postings.Where(p => p.To is null)];
}
