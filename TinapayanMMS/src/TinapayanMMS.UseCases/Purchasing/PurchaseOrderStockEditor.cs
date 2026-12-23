using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// What came in on a purchase order (docs/adr/0045). Its Receive tab is the order's own table of what came, and there is no
/// form of it: Save settles stock with what the tab says, under the order's number, so a line added brings goods in, one
/// taken off or lowered reverses them, and the order always agrees with stock. What goes back to the supplier is a return's
/// (docs/adr/0050), which keeps the line it takes back from dropping under it. Seeing them needs the Purchase Orders right's View; changing them Receiving's Edit. Save takes the order's
/// row first, so two deliveries typed at once can't both count against what's still to come, and moves its saved version on.
/// </summary>
public interface IPurchaseOrderStockEditor
{
    Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the tab as typed and settles stock with it, the order's lines keeping count of what came; with
    /// Receive Everything's <see cref="PurchaseOrderStockRequest.Completes"/>, completes the order once nothing is still to
    /// come. Refused whole, nothing written, when it would take stock that has been used or moved below 0.
    /// </summary>
    Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderStockEditor"/>
internal sealed class PurchaseOrderStockEditor(
    IUnitOfWork unitOfWork, IPurchaseOrderRepository orders, IPurchaseOrderStockRepository lines, IItemRepository items, IStockReturnRepository returns,
    PurchaseOrderStockSettling settling, ICurrentUser current, IChangeFeed changes, TimeProvider clock) : IPurchaseOrderStockEditor
{
    public const string NothingTypedText = "Type what came in first: a line for each of the order's items that did.";

    public async Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        return new([.. (await lines.ReceivedOfOrderAsync(orderId, cancellationToken)).Select(Detail)]);
    }

    public async Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        if (request.Completes)
        {
            // Completing it takes what Complete Order does.
            AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        }

        var (moved, priced) = await unitOfWork.RunAsync(async () => await SettleAsync(request, user.Id, cancellationToken), cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, request.OrderId);
        if (moved.Count > 0)
        {
            changes.Published(ChangeArea.Stock, 0);
        }

        foreach (var itemId in moved.Union(priced))
        {
            changes.Published(ChangeArea.Items, itemId);
        }
    }

    // The order taken and checked, then its Receive tab settled, never under what a return took back of it, and what it asks
    // of stock posted, what comes in before what goes out; then the order's lines count what came, and its step follows.
    // The items whose stock moved, and those whose supplier's last price follows what came (docs/adr/0053).
    private async Task<(IReadOnlyList<int> Moved, IReadOnlyList<int> Priced)> SettleAsync(PurchaseOrderStockRequest request, int userId, CancellationToken cancellationToken)
    {
        await orders.LockAsync(request.OrderId, cancellationToken);
        var order = await orders.FindAsync(request.OrderId, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(order.Number ?? "the order", order.UpdatedAt, request.OpenedSavedAt);
        var storedReceived = await lines.ReceivedOfOrderAsync(order.Id, cancellationToken);
        var received = storedReceived;
        List<StockPosting> postings = [];
        List<int> priced = [];
        if (request.Received is { } typedReceived)
        {
            received = Entities(typedReceived, storedReceived);
            var changed = Changed(storedReceived, received);
            EnsureCanChange(order, changed);
            await items.LockAsync(storedReceived.Concat(received).Select(l => l.ItemId), cancellationToken);
            var known = await ReceivingItems.OfAsync(items, received.Select(l => l.ItemId), cancellationToken);
            PurchaseOrderReceivingRules.Normalize(
                order, received, known, DateOnly.FromDateTime(clock.GetLocalNow().DateTime), storedReceived.ToDictionary(l => l.Id));
            StockReturnRules.EnsureReceivedKept(
                storedReceived, received, await returns.AgainstAsync(ReturnDirection.ToSupplier, [.. storedReceived.Select(l => l.Id)], cancellationToken));
            priced = DeliveriesChanged(storedReceived, received);
            postings.AddRange(await settling.SettleReceivedAsync(order, storedReceived, received, cancellationToken));

            // What brought no stock in still came from the order's supplier (docs/adr/0047): PostAsync names the supplier
            // of what did.
            if (changed && received.Where(l => !l.BringsStock).Select(l => l.ItemId).Distinct().ToList() is { Count: > 0 } unstocked)
            {
                await lines.SetLastSupplierAsync(unstocked, cancellationToken);
            }
        }

        var moved = await settling.PostAsync(postings, userId, cancellationToken);
        Count(order, received);
        if (request.Completes && !PurchaseOrderRules.EndsShort(order.Lines))
        {
            (order.Status, order.Reason) = (PurchaseOrderStatus.Received, null);
        }

        await orders.SaveAsync(order, cancellationToken);
        await items.PriceFromDeliveriesAsync(order.SupplierId, priced, cancellationToken);
        return ([.. moved.Distinct()], priced);
    }

    // The items a delivery was added, taken off or dated otherwise of: a line whose quantity, place or reference alone was
    // corrected says nothing new of what its item cost.
    private static List<int> DeliveriesChanged(IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed)
    {
        HashSet<(int, int, int, DateOnly)> was = [.. stored.Select(DeliveryOf)];
        was.SymmetricExceptWith(typed.Select(DeliveryOf));
        return [.. was.Select(d => d.Item2).Distinct()];
    }

    private static (int, int, int, DateOnly) DeliveryOf(ReceivedLine l) => (l.Id, l.ItemId, l.PurchaseOrderLineId, l.ReceivedOn);

    // What came, counted on the order's lines (standard units), and its step as what's come leaves it: an open
    // order is partly received once anything has come, and open again once nothing has. Only Complete Order and Receive
    // Everything complete it (docs/adr/0027).
    private static void Count(PurchaseOrder order, IReadOnlyList<ReceivedLine> received)
    {
        foreach (var line in order.Lines)
        {
            line.ReceivedStandardQuantity = received.Where(l => l.PurchaseOrderLineId == line.Id).Sum(l => l.StandardQuantity);
        }

        if (PurchaseOrderRules.IsOpen(order.Status))
        {
            order.Status = PurchaseOrderRules.OpenStatus(order.Lines);
        }
    }

    // Goods come in on an open order alone: a completed one is reopened first (docs/adr/0045). A save that changes nothing of
    // the tab is let through, so saving the order itself doesn't ask for that.
    private static void EnsureCanChange(PurchaseOrder order, bool changed)
    {
        if (!changed)
        {
            return;
        }

        if (order.Number is null)
        {
            throw new BusinessRuleException("Save the order first: it's numbered as it's saved.");
        }

        if (!PurchaseOrderRules.IsOpen(order.Status))
        {
            throw new BusinessRuleException(
                PurchaseOrderRules.IsCompleted(order.Status) ? $"{order.Number} is completed: reopen it for goods to come in on it again."
                : $"{order.Number} is cancelled: nothing comes against it.");
        }
    }

    // The lines as typed, over those saved: one naming a line of the order keeps it, any other is new.
    private static List<ReceivedLine> Entities(IReadOnlyList<ReceivedLineDetail> typed, IReadOnlyList<ReceivedLine> stored)
    {
        var ids = stored.Select(l => l.Id).ToHashSet();
        return [.. typed.Select(l => new ReceivedLine
        {
            Id = ids.Contains(l.Id) ? l.Id : 0,
            PurchaseOrderLineId = l.PurchaseOrderLineId,
            ItemId = l.ItemId,
            UnitId = l.UnitId,
            Quantity = l.Quantity,
            LocationId = l.LocationId,
            Sublocation = l.Sublocation ?? string.Empty,
            ReceivedOn = l.ReceivedOn,
            Reference = l.Reference,
        })];
    }

    // Whether the tab says anything else than it did when last saved, its lines' order included.
    private static bool Changed(IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed) =>
        !stored.Select(Of).SequenceEqual(typed.Select(Of));

    private static (int, int, int, int, decimal, int, string, DateOnly, string?) Of(ReceivedLine l) => (
        l.Id, l.PurchaseOrderLineId, l.ItemId, l.UnitId, l.Quantity, l.LocationId, l.Sublocation.Trim().ToUpperInvariant(),
        l.ReceivedOn, l.Reference?.Trim());

    private static ReceivedLineDetail Detail(ReceivedLine l) => new(
        l.Id, l.PurchaseOrderLineId, l.ItemId, l.UnitId, l.Quantity, l.LocationId, l.Sublocation, l.ReceivedOn,
        l.Reference, l.UomFactor, l.StandardQuantity, l.UnitPrice, l.BringsStock);
}
