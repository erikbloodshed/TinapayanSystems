using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// A purchase order's Return tab (docs/adr/0027), for IPurchaseOrderStockEditor: a return draft tied to the order, at most
/// one, which Save keeps and Return posts as a numbered RTV, its lots taken out of stock; each line takes back goods one of
/// the order's receipt lines accepted (PurchaseOrderReturningRules), and what goes back is counted on the order's lines
/// without making them still to come. Run in the editor's transaction, the order's row taken.
/// </summary>
internal sealed class PurchaseOrderReturns(
    ISupplierReturnRepository returns, IItemRepository items, IUnitOfMeasureRepository units, IStockReads stock, IFormNumberSource numbers, IStockPoster poster,
    TimeProvider clock)
{
    public const string NothingTypedText = "Pick what goes back first: a line for each lot of the order that does.";

    /// <summary>The Return tab: its draft, the lines posted returns took back, and the lots that can still go back.</summary>
    public async Task<(SupplierReturnDetail? Draft, IReadOnlyList<ReturnedOrderLine> Returned, IReadOnlyList<ReturnableLot> Returnable)> GetAsync(
        int orderId, IReadOnlyList<Receipt> receipts, CancellationToken cancellationToken)
    {
        var all = await returns.OfOrderAsync(orderId, cancellationToken);
        var draft = all.FirstOrDefault(r => r.Status == ReceiptStatus.Draft);
        var posted = receipts.Where(r => r.Status == ReceiptStatus.Posted).ToList();
        var made = receipts.Where(r => r.Status != ReceiptStatus.Draft).ToList();
        // Each receipt line's order line, as the Receive tab has it: 0 for a voided one's that let go of it (docs/adr/0043).
        var orderLineOf = made.SelectMany(r => r.Lines.Where(l => l.PurchaseOrderLineId is not null || r.Status == ReceiptStatus.Voided))
            .ToDictionary(l => l.Id, l => l.PurchaseOrderLineId ?? 0);
        var returned = all.Where(r => r.Status != ReceiptStatus.Draft).SelectMany(r => r.Lines
                .Where(l => l.ReceiptLineId is { } id && orderLineOf.ContainsKey(id))
                .Select(l => new ReturnedOrderLine(
                    r.Id, l.Id, r.Number!, r.ReturnedOn, l.ReceiptLineId!.Value, orderLineOf[l.ReceiptLineId.Value], l.ItemId, string.Empty, l.LocationId,
                    l.Sublocation, l.Quantity, r.Reason, r.Status == ReceiptStatus.Voided)))
            .ToList();
        var left = await LeftAsync(posted, all, cancellationToken);
        var lots = (await stock.AllLotsAsync(cancellationToken)).ToLookup(l => l.LotId);
        var lotNumbers = made.SelectMany(r => r.Lines).Where(l => l.LotId is not null).ToDictionary(l => l.Id, l => l.LotNumber);
        var returnable = left.Values.SelectMany(from => lots[from.LotId].Select(at => new ReturnableLot(
                from.ReceiptLineId, from.ReceiptNumber, from.PurchaseOrderLineId, from.ItemId, from.LotId, from.LotNumber, at.ExpiryDate, at.LocationId,
                at.Sublocation, at.Quantity, from.Left)))
            .ToList();

        // A draft's line from a place its lot has gone from since still shows, with none on hand there.
        foreach (var line in draft?.Lines ?? [])
        {
            if (line.ReceiptLineId is { } id && left.TryGetValue(id, out var from)
                && !returnable.Any(r => r.ReceiptLineId == id && r.LocationId == line.LocationId && r.Sublocation == line.Sublocation))
            {
                returnable.Add(new ReturnableLot(
                    id, from.ReceiptNumber, from.PurchaseOrderLineId, from.ItemId, from.LotId, from.LotNumber, null, line.LocationId, line.Sublocation, 0m, from.Left));
            }
        }

        return (
            draft is null ? null : Detail(draft, orderId),
            [.. returned.Select(l => l with { LotNumber = lotNumbers.GetValueOrDefault(l.ReceiptLineId, string.Empty) })],
            returnable);
    }

    /// <summary>
    /// Keeps the Return tab's draft as typed, checked; one with no line is let go. Lines need an order goods have come
    /// against; why they go back is asked for only on Return.
    /// </summary>
    public async Task<(SupplierReturn? Draft, IReadOnlyDictionary<int, ReturnableReceiptLine> Returnable)> PrepareAsync(
        PurchaseOrder order, IReadOnlyList<Receipt> receipts, SupplierReturnDetail typed, int userId, CancellationToken cancellationToken)
    {
        var all = await returns.OfOrderAsync(order.Id, cancellationToken);
        var stored = all.FirstOrDefault(r => r.Status == ReceiptStatus.Draft);
        var found = new SupplierReturn
        {
            Id = stored?.Id ?? 0,
            Status = ReceiptStatus.Draft,
            ReturnedOn = typed.ReturnedOn,
            SupplierId = order.SupplierId,
            PurchaseOrderId = order.Id,
            Reason = TextRules.Optional(typed.Reason, SupplierReturn.ReasonMaxLength, "why it goes back"),
            CreatedByUserId = stored?.CreatedByUserId ?? userId,
            Lines = [.. typed.Lines.Select(l => new SupplierReturnLine
            {
                ReceiptLineId = l.ReceiptLineId, LocationId = l.LocationId, Sublocation = l.Sublocation ?? string.Empty, Quantity = l.Quantity,
                ReturnedOn = l.ReturnedOn, Reason = TextRules.Optional(l.Reason, SupplierReturn.ReasonMaxLength, "why it goes back"),
            })],
        };
        var returnable = await LeftAsync(receipts, all, cancellationToken);
        if (found.Lines.Count == 0)
        {
            if (stored is not null)
            {
                await returns.DeleteAsync(stored.Id, cancellationToken);
            }

            return (null, returnable);
        }

        if (!PurchaseOrderReturningRules.CanReturn(order.Status))
        {
            throw new BusinessRuleException($"Nothing has come against {order.Number}: there's nothing of it to send back.");
        }

        var unitNames = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var wanted = returnable.Values.Select(r => r.ItemId).ToHashSet();
        var known = (await items.ListAsync(cancellationToken)).Where(i => wanted.Contains(i.Id)).ToDictionary(
            i => i.Id, i => new ReceivingItem(i.Id, i.Name, i.TracksExpiry, ReceivingItems.FactorsOf(i), unitNames.GetValueOrDefault(i.StandardUnitId, string.Empty)));
        PurchaseOrderReturningRules.Check(order, found, returnable, known);
        await returns.SaveAsync(found, cancellationToken);
        return (found, returnable);
    }

    /// <summary>
    /// Readies a draft <see cref="PrepareAsync"/> kept for a Return. One that posts only the lines at
    /// <paramref name="indexes"/> moves the rest into a new draft, with its header, so an order's RTVs keep the order they
    /// were posted in. The RTV goes back on the day its rows say and for their reason, when they say one, else the tab's,
    /// and its lines say the same.
    /// </summary>
    public async Task SplitAsync(SupplierReturn draft, IReadOnlyList<int>? indexes, CancellationToken cancellationToken)
    {
        var posted = PurchaseOrderRules.PostedLines(draft.Lines.Count, indexes);
        if (posted.Count < draft.Lines.Count)
        {
            var kept = new SupplierReturn
            {
                Status = ReceiptStatus.Draft, ReturnedOn = draft.ReturnedOn, SupplierId = draft.SupplierId, PurchaseOrderId = draft.PurchaseOrderId,
                Reason = draft.Reason, CreatedByUserId = draft.CreatedByUserId, Lines = [.. draft.Lines.Where((_, i) => !posted.Contains(i))],
            };
            draft.Lines = [.. posted.Select(i => draft.Lines[i])];
            foreach (var lines in new[] { draft.Lines, kept.Lines })
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    lines[i].SortOrder = i + 1;
                }
            }

            await returns.SaveAsync(kept, cancellationToken);
        }

        if (draft.Lines.Select(l => l.ReturnedOn).Distinct().ToList() is [{ } day])
        {
            draft.ReturnedOn = day;
        }

        if (draft.Lines.Select(l => l.Reason).Distinct().ToList() is [{ } reason])
        {
            draft.Reason = reason;
        }

        foreach (var line in draft.Lines)
        {
            (line.ReturnedOn, line.Reason) = (draft.ReturnedOn, draft.Reason);
        }
    }

    /// <summary>
    /// Posts a draft <see cref="PrepareAsync"/> kept: numbered RTV-YYYY-####, its lots taken out of stock, and what went back
    /// counted on the order's lines (the caller saves the order). The items it took out.
    /// </summary>
    public async Task<IReadOnlyList<int>> PostAsync(
        SupplierReturn draft, PurchaseOrder order, IReadOnlyDictionary<int, ReturnableReceiptLine> returnable, int userId, CancellationToken cancellationToken)
    {
        draft.Reason = TextRules.Required(draft.Reason, SupplierReturn.ReasonMaxLength, "why it goes back");
        draft.Number = await numbers.TakeNumberAsync(FormNumbers.SupplierReturns, draft.ReturnedOn.Year, cancellationToken);
        draft.Status = ReceiptStatus.Posted;
        draft.PostedByUserId = userId;
        draft.PostedAt = clock.GetLocalNow().DateTime;
        await returns.SaveAsync(draft, cancellationToken);
        await poster.PostAsync(
            [.. draft.Lines.Select(l => new StockPosting(
                StockMovementType.SupplierReturn, l.ItemId, l.LotId, l.Quantity, new StockPlace(l.LocationId, l.Sublocation), null,
                FormNumbers.SupplierReturns, draft.Id, draft.Number, Remarks: draft.Reason))],
            userId,
            cancellationToken);
        foreach (var back in draft.Lines.GroupBy(l => returnable[l.ReceiptLineId!.Value].PurchaseOrderLineId))
        {
            var line = order.Lines.Single(l => l.Id == back.Key);
            line.ReturnedStandardQuantity += back.Sum(l => l.Quantity);
        }

        return [.. draft.Lines.Select(l => l.ItemId).Distinct()];
    }

    // Each accepted, lotted line of the order's posted receipts, with what's left of it to go back after the order's posted
    // returns, and after what returns with no order took of its lot, made before orders had a Return tab: taken off the
    // order's lines of the lot in turn, so none goes back twice.
    private async Task<Dictionary<int, ReturnableReceiptLine>> LeftAsync(
        IReadOnlyList<Receipt> receipts, IReadOnlyList<SupplierReturn> returnsOfOrder, CancellationToken cancellationToken)
    {
        var back = returnsOfOrder.Where(r => r.Status == ReceiptStatus.Posted).SelectMany(r => r.Lines).Where(l => l.ReceiptLineId is not null)
            .GroupBy(l => l.ReceiptLineId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var lines = receipts.Where(r => r.Status == ReceiptStatus.Posted)
            .SelectMany(r => r.Lines.Where(l => !l.IsRejected && l.LotId is not null && l.PurchaseOrderLineId is not null).Select(l => new ReturnableReceiptLine(
                l.Id, r.Number!, l.PurchaseOrderLineId!.Value, l.ItemId, l.LotId!.Value, l.LotNumber,
                PurchaseOrderReturningRules.Left(l.StandardQuantity, back.GetValueOrDefault(l.Id)))))
            .ToList();
        var withNoOrder = new Dictionary<int, decimal>(await returns.ReturnedWithNoOrderAsync([.. lines.Select(l => l.LotId).Distinct()], cancellationToken));
        var left = new Dictionary<int, ReturnableReceiptLine>();
        foreach (var line in lines)
        {
            var taken = Math.Min(line.Left, withNoOrder.GetValueOrDefault(line.LotId));
            withNoOrder[line.LotId] = withNoOrder.GetValueOrDefault(line.LotId) - taken;
            if (line.Left - taken > 0m)
            {
                left[line.ReceiptLineId] = line with { Left = line.Left - taken };
            }
        }

        return left;
    }

    private static SupplierReturnDetail Detail(SupplierReturn found, int orderId) => new(
        found.Id, found.Number, found.Status, found.ReturnedOn, found.SupplierId, found.Reason, null, found.PostedAt, found.UpdatedAt,
        [.. found.Lines.Select(l => new SupplierReturnLineDetail(l.ItemId, l.LotId, l.LocationId, l.Sublocation, l.Quantity, l.ReceiptLineId, l.ReturnedOn, l.Reason))],
        orderId);
}
