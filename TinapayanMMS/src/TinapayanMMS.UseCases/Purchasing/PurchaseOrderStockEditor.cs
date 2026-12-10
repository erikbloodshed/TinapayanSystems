using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// Goods received on a purchase order (docs/adr/0027). Its Receive tab is a receipt draft tied to it, at most one: Save
/// keeps it, Receive posts it as a numbered RR (ReceiptPosting), and the tab starts empty again, so an order comes in as
/// many parts as it takes. Seeing it needs the Purchase Orders right's View; receiving, Receiving's Edit. Each takes the
/// order's row first, so two at once can't both count against what's still to come, and moves its saved version on.
/// </summary>
public interface IPurchaseOrderStockEditor
{
    Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken);

    /// <summary>Keeps the Receive tab's draft as typed; one with no line is let go.</summary>
    Task SaveReceiveAsync(PurchaseOrderReceiveRequest request, CancellationToken cancellationToken);

    /// <summary>Posts the Receive tab's draft as typed; its RR number.</summary>
    Task<string> ReceiveAsync(PurchaseOrderReceiveRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderStockEditor"/>
internal sealed class PurchaseOrderStockEditor(
    IUnitOfWork unitOfWork, IPurchaseOrderRepository orders, IReceiptRepository receipts, IItemRepository items, ReceiptPosting posting,
    ICurrentUser current, IChangeFeed changes) : IPurchaseOrderStockEditor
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

        return new(
            draft is null ? null : ReceiptMapping.Detail(draft, null),
            [.. all.Where(r => r.Status == ReceiptStatus.Posted).SelectMany(r => r.Lines
                .Where(l => l.PurchaseOrderLineId is not null)
                .Select(l => new ReceivedOrderLine(
                    r.Id, l.Id, r.Number!, r.ReceivedOn, l.PurchaseOrderLineId!.Value, l.ItemId, l.UnitId, l.Quantity, l.StandardQuantity,
                    l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.IsRejected, l.RejectReason)))]);
    }

    public async Task SaveReceiveAsync(PurchaseOrderReceiveRequest request, CancellationToken cancellationToken)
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

    public async Task<string> ReceiveAsync(PurchaseOrderReceiveRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        var (receiptId, number, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var (order, draft) = await PrepareAsync(request, user.Id, cancellationToken);
                if (draft is null)
                {
                    throw new BusinessRuleException(NothingTypedText);
                }

                var itemIds = await posting.PostAsync(draft, order, user.Id, cancellationToken);
                return (draft.Id, draft.Number!, itemIds);
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, request.OrderId);
        changes.Published(ChangeArea.Receiving, receiptId);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return number;
    }

    // The order taken and checked, then its tab's draft saved as typed, or let go with no line; the order's saved version
    // moves on, so the form holds one.
    private async Task<(PurchaseOrder Order, Receipt? Draft)> PrepareAsync(PurchaseOrderReceiveRequest request, int userId, CancellationToken cancellationToken)
    {
        await orders.LockAsync(request.OrderId, cancellationToken);
        var order = await orders.FindAsync(request.OrderId, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(order.Number ?? "the order", order.UpdatedAt, request.OpenedSavedAt);
        if (!PurchaseOrderRules.IsOpen(order.Status))
        {
            throw new BusinessRuleException($"{order.Number} isn't placed, or has come in already: nothing more comes against it.");
        }

        var drafts = (await receipts.OfOrderAsync(order.Id, cancellationToken)).Where(r => r.Status == ReceiptStatus.Draft).ToList();
        var stored = drafts.FirstOrDefault();
        foreach (var other in drafts.Skip(1))
        {
            await receipts.DeleteAsync(other.Id, cancellationToken);
        }

        var receipt = ReceiptMapping.Entity(request.Receipt);
        (receipt.Id, receipt.Status, receipt.Number, receipt.SupplierId, receipt.PurchaseOrderId, receipt.CreatedByUserId) =
            (stored?.Id ?? 0, ReceiptStatus.Draft, null, order.SupplierId, order.Id, stored?.CreatedByUserId ?? userId);
        Receipt? draft = null;
        if (receipt.Lines.Count == 0)
        {
            if (stored is not null)
            {
                await receipts.DeleteAsync(stored.Id, cancellationToken);
            }
        }
        else
        {
            var known = await ReceivingItems.OfAsync(items, receipt.Lines.Select(l => l.ItemId), cancellationToken);
            ReceiptRules.Normalize(receipt, known);
            PurchaseOrderReceivingRules.Check(order, receipt, known);
            await receipts.SaveAsync(receipt, cancellationToken);
            draft = receipt;
        }

        await orders.SaveAsync(order, cancellationToken);
        return (order, draft);
    }
}
