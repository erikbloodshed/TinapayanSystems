using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// Goods received on a purchase order, and sent back from it (docs/adr/0027). Its Receive tab is a receipt draft tied to
/// it, at most one: Save keeps it, and Receive posts its lines as a numbered RR (ReceiptPosting), a row at a time or all at
/// once, the rest kept, so an order comes in as many parts as it takes. Its Return tab is a return draft the same way,
/// Return posting it as an RTV (PurchaseOrderReturns). Seeing them needs the Purchase Orders right's View; the rest,
/// Receiving's Edit. Each takes the order's row first, so two at once can't both count against it, and moves its saved
/// version on.
/// </summary>
public interface IPurchaseOrderStockEditor
{
    Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken);

    /// <summary>Keeps the tabs' drafts as typed; one with no line is let go.</summary>
    Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps the tabs' drafts as typed and posts the Receive tab's lines the request names, or all of them; the RR's number.
    /// </summary>
    Task<string> ReceiveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps the tabs' drafts as typed and posts the Return tab's lines the request names, or all of them; the RTV's number.
    /// </summary>
    Task<string> ReturnAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderStockEditor"/>
internal sealed class PurchaseOrderStockEditor(
    IUnitOfWork unitOfWork, IPurchaseOrderRepository orders, IReceiptRepository receipts, IItemRepository items, ReceiptPosting posting,
    PurchaseOrderReturns returning, ICurrentUser current, IChangeFeed changes) : IPurchaseOrderStockEditor
{
    public const string NothingTypedText = "Type what came in first: a line for each of the order's items that did.";

    public async Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var all = await receipts.OfOrderAsync(orderId, cancellationToken);
        var drafts = all.Where(r => r.Status == ReceiptStatus.Draft).ToList();
        var draft = drafts.FirstOrDefault();
        if (draft is not null)
        {
            // Drafts made against the order on Receiving before it had a Receive tab show as one; Save keeps them so.
            draft.Lines = [.. drafts.SelectMany(d => d.Lines)];
        }

        var (returnDraft, returned, returnable) = await returning.GetAsync(orderId, all, cancellationToken);
        return new(
            draft is null ? null : ReceiptMapping.Detail(draft, null),
            [.. all.Where(r => r.Status != ReceiptStatus.Draft).SelectMany(r => r.Lines
                .Where(l => l.PurchaseOrderLineId is not null || r.Status == ReceiptStatus.Voided)
                .Select(l => new ReceivedOrderLine(
                    r.Id, l.Id, r.Number!, r.ReceivedOn, l.PurchaseOrderLineId ?? 0, l.ItemId, l.UnitId, l.Quantity, l.StandardQuantity,
                    l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.IsRejected, l.RejectReason, r.Reference, l.Temperature, r.Status == ReceiptStatus.Voided)))],
            returnDraft,
            returned,
            returnable);
    }

    public async Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        await unitOfWork.RunAsync(
            async () =>
            {
                await PrepareAsync(request, user.Id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, request.OrderId);
    }

    public async Task<string> ReceiveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        if (request.Completes)
        {
            // Completing it takes what Complete Order does.
            AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        }

        var (id, number, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var prepared = await PrepareAsync(request, user.Id, cancellationToken);
                var draft = prepared.Receipt ?? throw new BusinessRuleException(NothingTypedText);
                var kept = await SplitAsync(prepared.Order, draft, request.Posting, cancellationToken);
                var ids = await posting.PostAsync(draft, prepared.Order, user.Id, cancellationToken);
                if (request.Completes && !PurchaseOrderRules.EndsShort(prepared.Order.Lines))
                {
                    await CompleteAsync(prepared.Order, kept, cancellationToken);
                }

                return (draft.Id, draft.Number!, ids);
            },
            cancellationToken);
        Published(request.OrderId, id, itemIds);
        return number;
    }

    // Readies the Receive tab's draft for a Receive. One that posts only the lines at the request's indexes moves the rest
    // into a new draft, with its header, so an order's RRs keep the order they were posted in; the draft left to post is
    // checked again on its own, so a line typed in a unit that doesn't divide what's still to come brings in all of it. The
    // RR is dated the day its rows came, when they say one, else the tab's date, and its lines say the same. The new draft;
    // none when it posts them all.
    private async Task<Receipt?> SplitAsync(PurchaseOrder order, Receipt draft, IReadOnlyList<int>? indexes, CancellationToken cancellationToken)
    {
        var posted = PurchaseOrderRules.PostedLines(draft.Lines.Count, indexes);
        Receipt? kept = null;
        if (posted.Count < draft.Lines.Count)
        {
            kept = new Receipt
            {
                Status = ReceiptStatus.Draft, ReceivedOn = draft.ReceivedOn, SupplierId = draft.SupplierId, PurchaseOrderId = draft.PurchaseOrderId,
                Reference = draft.Reference, Remarks = draft.Remarks, CreatedByUserId = draft.CreatedByUserId,
                Lines = [.. draft.Lines.Where((_, i) => !posted.Contains(i))],
            };
            draft.Lines = [.. posted.Select(i => draft.Lines[i])];
            foreach (var lines in new[] { draft.Lines, kept.Lines })
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    lines[i].SortOrder = i + 1;
                }
            }

            await receipts.SaveAsync(kept, cancellationToken);
            PurchaseOrderReceivingRules.Check(order, draft);
        }

        if (draft.Lines.Select(l => l.ReceivedOn).Distinct().ToList() is [{ } day])
        {
            draft.ReceivedOn = day;
        }

        foreach (var line in draft.Lines)
        {
            line.ReceivedOn = draft.ReceivedOn;
        }

        return kept;
    }

    // Receive's completing, nothing being still to come: the order completed as Complete Order completes it, and what was
    // left on its Receive tab let go of.
    private async Task CompleteAsync(PurchaseOrder order, Receipt? kept, CancellationToken cancellationToken)
    {
        if (kept is not null)
        {
            await receipts.DeleteAsync(kept.Id, cancellationToken);
        }

        (order.Status, order.Reason) = (PurchaseOrderStatus.Received, null);
        await orders.SaveAsync(order, cancellationToken);
    }

    public async Task<string> ReturnAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        var (id, number, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var prepared = await PrepareAsync(request, user.Id, cancellationToken);
                var draft = prepared.Return ?? throw new BusinessRuleException(PurchaseOrderReturns.NothingTypedText);
                await returning.SplitAsync(draft, request.Posting, cancellationToken);
                var ids = await returning.PostAsync(draft, prepared.Order, prepared.Returnable, user.Id, cancellationToken);
                await orders.SaveAsync(prepared.Order, cancellationToken);
                return (draft.Id, draft.Number!, ids);
            },
            cancellationToken);
        Published(request.OrderId, id, itemIds);
        return number;
    }

    // A receipt or return posted: the order, the form (Receiving's area has both), the stock and its items.
    private void Published(int orderId, int formId, IReadOnlyList<int> itemIds)
    {
        changes.Published(ChangeArea.PurchaseOrders, orderId);
        changes.Published(ChangeArea.Receiving, formId);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }
    }

    // The order taken and checked, then its tabs' drafts saved as typed, or let go with no line; the order's saved version
    // moves on, so the form holds one.
    private async Task<Prepared> PrepareAsync(PurchaseOrderStockRequest request, int userId, CancellationToken cancellationToken)
    {
        await orders.LockAsync(request.OrderId, cancellationToken);
        var order = await orders.FindAsync(request.OrderId, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(order.Number ?? "the order", order.UpdatedAt, request.OpenedSavedAt);
        var ofOrder = await receipts.OfOrderAsync(order.Id, cancellationToken);
        var receipt = request.Receipt is { } typed ? await PrepareReceiptAsync(order, ofOrder, typed, userId, cancellationToken) : null;
        var (back, returnable) = request.Return is { } typedReturn
            ? await returning.PrepareAsync(order, ofOrder, typedReturn, userId, cancellationToken)
            : (null, new Dictionary<int, ReturnableReceiptLine>());
        await orders.SaveAsync(order, cancellationToken);
        return new(order, receipt, back, returnable);
    }

    private async Task<Receipt?> PrepareReceiptAsync(PurchaseOrder order, IReadOnlyList<Receipt> ofOrder, ReceiptDetail typed, int userId, CancellationToken cancellationToken)
    {
        var drafts = ofOrder.Where(r => r.Status == ReceiptStatus.Draft).ToList();
        var stored = drafts.FirstOrDefault();
        foreach (var other in drafts.Skip(1))
        {
            await receipts.DeleteAsync(other.Id, cancellationToken);
        }

        var receipt = ReceiptMapping.Entity(typed);
        (receipt.Id, receipt.Status, receipt.Number, receipt.SupplierId, receipt.PurchaseOrderId, receipt.CreatedByUserId) =
            (stored?.Id ?? 0, ReceiptStatus.Draft, null, order.SupplierId, order.Id, stored?.CreatedByUserId ?? userId);
        if (receipt.Lines.Count == 0)
        {
            if (stored is not null)
            {
                await receipts.DeleteAsync(stored.Id, cancellationToken);
            }

            return null;
        }

        if (!PurchaseOrderRules.IsOpen(order.Status) || order.Number is null)
        {
            throw new BusinessRuleException(PurchaseOrderRules.IsCompleted(order.Status)
                ? $"{order.Number} is completed: reopen it to receive more against it."
                : order.Number is null ? "Save the order first: it's numbered as it's saved." : $"{order.Number} is cancelled: nothing comes against it.");
        }

        var known = await ReceivingItems.OfAsync(items, receipt.Lines.Select(l => l.ItemId), cancellationToken);
        ReceiptRules.Normalize(receipt, known);
        PurchaseOrderReceivingRules.Check(order, receipt);
        await receipts.SaveAsync(receipt, cancellationToken);
        return receipt;
    }

    private sealed record Prepared(PurchaseOrder Order, Receipt? Receipt, SupplierReturn? Return, IReadOnlyDictionary<int, ReturnableReceiptLine> Returnable);
}
