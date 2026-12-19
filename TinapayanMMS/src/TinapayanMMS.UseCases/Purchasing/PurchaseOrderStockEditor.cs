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
/// What came in on a purchase order and what went back (docs/adr/0045). Its Receive tab is the order's own table of what
/// came, its Return tab of what went back, and there is no form of either: Save settles stock with what the tabs say, under
/// the order's number, so a line added brings goods in, one taken off or lowered reverses them, and the order always agrees
/// with stock. Seeing them needs the Purchase Orders right's View; changing them Receiving's Edit. Save takes the order's
/// row first, so two deliveries typed at once can't both count against what's still to come, and moves its saved version on.
/// </summary>
public interface IPurchaseOrderStockEditor
{
    Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the tabs as typed and settles stock with them, the order's lines keeping count of what came and went back; with
    /// Receive Everything's <see cref="PurchaseOrderStockRequest.Completes"/>, completes the order once nothing is still to
    /// come. Refused whole, nothing written, when it would take stock that has been used or moved below 0.
    /// </summary>
    Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderStockEditor"/>
internal sealed class PurchaseOrderStockEditor(
    IUnitOfWork unitOfWork, IPurchaseOrderRepository orders, IPurchaseOrderStockRepository lines, IItemRepository items, IUnitOfMeasureRepository units,
    IStockReads stock, IStockPoster poster, PurchaseOrderStockSettling settling, ICurrentUser current, IChangeFeed changes) : IPurchaseOrderStockEditor
{
    public const string NothingTypedText = "Type what came in first: a line for each of the order's items that did.";

    public async Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var received = await lines.ReceivedOfOrderAsync(orderId, cancellationToken);
        var returned = await lines.ReturnedOfOrderAsync(orderId, cancellationToken);
        return new(
            [.. received.Select(Detail)],
            [.. returned.Select(Detail)],
            await ReturnableAsync(received, returned, cancellationToken));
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

        var moved = await unitOfWork.RunAsync(async () => await SettleAsync(request, user.Id, cancellationToken), cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, request.OrderId);
        if (moved.Count > 0)
        {
            changes.Published(ChangeArea.Stock, 0);
            foreach (var itemId in moved)
            {
                changes.Published(ChangeArea.Items, itemId);
            }
        }
    }

    // The order taken and checked, then its Return tab settled and its Receive tab after it (so a row taken off the Return
    // tab goes before the received line it hangs off), and what both ask of stock posted in one go, what comes in before
    // what goes out, so a delivery raised and partly sent back can go in one save; then the order's lines count what came
    // and went back, and its step follows. The items whose stock moved.
    private async Task<IReadOnlyList<int>> SettleAsync(PurchaseOrderStockRequest request, int userId, CancellationToken cancellationToken)
    {
        await orders.LockAsync(request.OrderId, cancellationToken);
        var order = await orders.FindAsync(request.OrderId, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(order.Number ?? "the order", order.UpdatedAt, request.OpenedSavedAt);
        var storedReceived = await lines.ReceivedOfOrderAsync(order.Id, cancellationToken);
        var storedReturned = await lines.ReturnedOfOrderAsync(order.Id, cancellationToken);
        var received = storedReceived;
        var returned = storedReturned;
        List<StockPosting> postings = [];

        if (request.Returned is { } typedReturns)
        {
            returned = Entities(typedReturns, storedReturned);
            EnsureCanChange(order, Changed(storedReturned, returned), goesBack: true);
            await NormalizeReturnedAsync(order, storedReceived, returned, cancellationToken);
            postings.AddRange(await settling.SettleReturnedAsync(order, storedReturned, returned, cancellationToken));
        }

        if (request.Received is { } typedReceived)
        {
            received = Entities(typedReceived, storedReceived);
            var changed = Changed(storedReceived, received);
            EnsureCanChange(order, changed);
            // The items read once, so what Normalize keeps of a lot and what TakeLotsAsync makes of it agree.
            var known = await ReceivingItems.OfAsync(items, received.Select(l => l.ItemId), cancellationToken);
            PurchaseOrderReceivingRules.Normalize(order, received, known, storedReceived.ToDictionary(l => l.Id));
            await TakeLotsAsync(order, received, storedReceived, known, cancellationToken);
            postings.AddRange(await settling.SettleReceivedAsync(order, storedReceived, received, returned, cancellationToken));

            // What brought no stock in still came from the order's supplier (docs/adr/0047): PostAsync names the supplier
            // of what did.
            if (changed && received.Where(l => l.LotId is null).Select(l => l.ItemId).Distinct().ToList() is { Count: > 0 } unstocked)
            {
                await lines.SetLastSupplierAsync(unstocked, cancellationToken);
            }
        }

        var moved = await settling.PostAsync(postings, userId, cancellationToken);
        Count(order, received, returned);
        if (request.Completes && !PurchaseOrderRules.EndsShort(order.Lines))
        {
            (order.Status, order.Reason) = (PurchaseOrderStatus.Received, null);
        }

        await orders.SaveAsync(order, cancellationToken);
        return [.. moved.Distinct()];
    }

    // What came and went back, counted on the order's lines (standard units), and its step as what's come leaves it: an open
    // order is partly received once anything has come, and open again once nothing has. Only Complete Order and Receive
    // Everything complete it (docs/adr/0027).
    private static void Count(PurchaseOrder order, IReadOnlyList<ReceivedLine> received, IReadOnlyList<ReturnedLine> returned)
    {
        var lineOf = received.ToDictionary(l => l.Id, l => l.PurchaseOrderLineId);
        foreach (var line in order.Lines)
        {
            line.ReceivedStandardQuantity = received.Where(l => l.PurchaseOrderLineId == line.Id).Sum(l => l.StandardQuantity);
            line.ReturnedStandardQuantity = returned.Where(l => lineOf.GetValueOrDefault(l.ReceivedLineId) == line.Id).Sum(l => l.Quantity);
        }

        if (PurchaseOrderRules.IsOpen(order.Status))
        {
            order.Status = PurchaseOrderRules.OpenStatus(order.Lines);
        }
    }

    // Each received line's lot (docs/adr/0023), made or found as it's saved: one with no lot number of the supplier's keeps
    // the name it was saved under, else is named after the order and its row. One that brings no stock in, its item
    // non-stocked (docs/adr/0047), was left with none by PurchaseOrderReceivingRules.Normalize, and takes none.
    private async Task TakeLotsAsync(
        PurchaseOrder order, IReadOnlyList<ReceivedLine> received, IReadOnlyList<ReceivedLine> stored, IReadOnlyDictionary<int, ReceivingItem> known,
        CancellationToken cancellationToken)
    {
        var was = stored.ToDictionary(l => l.Id);

        // The names the order's rows hold already, those of rows taken off in this save included: a row is named after its
        // place in the table, but rows are inserted and moved about, so that place isn't the row's own to keep.
        HashSet<string> taken = new(
            received.Concat(stored).Select(l => l.LotNumber).Where(n => n.Length > 0), StringComparer.OrdinalIgnoreCase);
        foreach (var line in received)
        {
            if (!PurchaseOrderReceivingRules.BringsStock(line, known[line.ItemId], line.Id != 0 ? was.GetValueOrDefault(line.Id) : null))
            {
                line.LotId = null;
                continue;
            }

            if (line.LotNumber.Length == 0)
            {
                line.LotNumber = line.Id != 0 && was.TryGetValue(line.Id, out var before) && before.LotNumber.Length > 0
                    ? before.LotNumber
                    : FreeLotNumber(order.Number!, line.SortOrder, taken);
            }

            taken.Add(line.LotNumber);
            line.LotId = await poster.LotForAsync(line.ItemId, line.LotNumber, line.ExpiryDate, line.ReceivedOn, order.SupplierId, cancellationToken);
        }
    }

    // The order's own name for a row, from its place in the table on: the first that no other row of the order holds.
    private static string FreeLotNumber(string orderNumber, int sortOrder, HashSet<string> taken)
    {
        for (var at = sortOrder; ; at++)
        {
            var number = PurchaseOrderReceivingRules.LotNumberFor(orderNumber, at);
            if (taken.Add(number))
            {
                return number;
            }
        }
    }

    // The Return tab's lines checked against what came in on the order, each taking its item, lot and place in the table.
    private async Task NormalizeReturnedAsync(
        PurchaseOrder order, IReadOnlyList<ReceivedLine> received, IReadOnlyList<ReturnedLine> returned, CancellationToken cancellationToken)
    {
        // A line that brought no stock in (docs/adr/0047) has none to send back.
        var returnable = received.Where(l => l.LotId is not null).ToDictionary(
            l => l.Id, l => new ReturnableLine(l.Id, l.SortOrder, l.PurchaseOrderLineId, l.ItemId, l.LotId!.Value, l.LotNumber, l.StandardQuantity));
        var known = await ReceivingItems.OfAsync(items, units, returnable.Values.Select(r => r.ItemId), cancellationToken);
        PurchaseOrderReturningRules.Normalize(returned, returnable, known);
    }

    // The lots of the order that a Return line can pick: each received line's lot at each place it's at, with what's on hand
    // there, and the places its own rows name, where its lot has none left there since. A line that brought no stock in
    // (docs/adr/0047) has no lot to pick.
    private async Task<IReadOnlyList<ReturnableLot>> ReturnableAsync(
        IReadOnlyList<ReceivedLine> received, IReadOnlyList<ReturnedLine> returned, CancellationToken cancellationToken)
    {
        var lots = (await stock.AllLotsAsync(cancellationToken)).ToLookup(l => l.LotId);
        List<ReturnableLot> returnable = [];
        foreach (var (line, lotId) in received.Where(l => l.LotId is not null).Select(l => (l, l.LotId!.Value)))
        {
            returnable.AddRange(lots[lotId].Select(at => new ReturnableLot(
                line.Id, line.SortOrder, line.PurchaseOrderLineId, line.ItemId, lotId, line.LotNumber, at.ExpiryDate, at.LocationId, at.Sublocation,
                at.Quantity, line.StandardQuantity)));
            foreach (var place in Places(line, returned).Where(p => !returnable.Any(r => r.ReceivedLineId == line.Id && IsAt(r, p))))
            {
                returnable.Add(new(
                    line.Id, line.SortOrder, line.PurchaseOrderLineId, line.ItemId, lotId, line.LotNumber, line.ExpiryDate, place.LocationId,
                    place.Sublocation, 0m, line.StandardQuantity));
            }
        }

        return returnable;
    }

    // Where a received line's goods were put away, and where its own returned lines took them from.
    private static IEnumerable<(int LocationId, string Sublocation)> Places(ReceivedLine line, IReadOnlyList<ReturnedLine> returned) =>
        [(line.LocationId, line.Sublocation), .. returned.Where(r => r.ReceivedLineId == line.Id).Select(r => (r.LocationId, r.Sublocation))];

    private static bool IsAt(ReturnableLot lot, (int LocationId, string Sublocation) place) =>
        lot.LocationId == place.LocationId && string.Equals(lot.Sublocation, place.Sublocation, StringComparison.OrdinalIgnoreCase);

    // Goods come in on an open order alone: a completed one is reopened first (docs/adr/0045). What came in on it can still go
    // back to the supplier once it's completed, as the Return tab offers. A save that changes nothing of a tab is let through,
    // so saving the order itself doesn't ask for that.
    private static void EnsureCanChange(PurchaseOrder order, bool changed, bool goesBack = false)
    {
        if (!changed)
        {
            return;
        }

        if (order.Number is null)
        {
            throw new BusinessRuleException("Save the order first: it's numbered as it's saved.");
        }

        if (goesBack ? !PurchaseOrderReturningRules.CanReturn(order.Status) : !PurchaseOrderRules.IsOpen(order.Status))
        {
            throw new BusinessRuleException(
                PurchaseOrderRules.IsCompleted(order.Status) ? $"{order.Number} is completed: reopen it for goods to come in on it again."
                : order.Status == PurchaseOrderStatus.Cancelled ? $"{order.Number} is cancelled: nothing comes against it."
                : $"Nothing has come in on {order.Number}: there's nothing of it to send back.");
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
            LotNumber = l.LotNumber ?? string.Empty,
            ExpiryDate = l.ExpiryDate,
            LocationId = l.LocationId,
            Sublocation = l.Sublocation ?? string.Empty,
            Temperature = l.Temperature,
            ReceivedOn = l.ReceivedOn,
            Reference = l.Reference,
        })];
    }

    /// <inheritdoc cref="Entities(IReadOnlyList{ReceivedLineDetail}, IReadOnlyList{ReceivedLine})"/>
    private static List<ReturnedLine> Entities(IReadOnlyList<ReturnedLineDetail> typed, IReadOnlyList<ReturnedLine> stored)
    {
        var ids = stored.Select(l => l.Id).ToHashSet();
        return [.. typed.Select(l => new ReturnedLine
        {
            Id = ids.Contains(l.Id) ? l.Id : 0,
            ReceivedLineId = l.ReceivedLineId,
            LocationId = l.LocationId,
            Sublocation = l.Sublocation ?? string.Empty,
            Quantity = l.Quantity,
            ReturnedOn = l.ReturnedOn,
            Reason = l.Reason,
        })];
    }

    // Whether the tab says anything else than it did when last saved, its lines' order included.
    private static bool Changed(IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed) =>
        !stored.Select(Of).SequenceEqual(typed.Select(Of));

    /// <inheritdoc cref="Changed(IReadOnlyList{ReceivedLine}, IReadOnlyList{ReceivedLine})"/>
    private static bool Changed(IReadOnlyList<ReturnedLine> stored, IReadOnlyList<ReturnedLine> typed) =>
        !stored.Select(Of).SequenceEqual(typed.Select(Of));

    private static (int, int, int, int, decimal, string, DateOnly?, int, string, decimal?, DateOnly, string?) Of(ReceivedLine l) => (
        l.Id, l.PurchaseOrderLineId, l.ItemId, l.UnitId, l.Quantity, l.LotNumber.Trim(), l.ExpiryDate, l.LocationId, l.Sublocation.Trim().ToUpperInvariant(),
        l.Temperature, l.ReceivedOn, l.Reference?.Trim());

    /// <inheritdoc cref="Of(ReceivedLine)"/>
    private static (int, int, int, string, decimal, DateOnly, string?) Of(ReturnedLine l) => (
        l.Id, l.ReceivedLineId, l.LocationId, l.Sublocation.Trim().ToUpperInvariant(), l.Quantity, l.ReturnedOn, l.Reason?.Trim());

    private static ReceivedLineDetail Detail(ReceivedLine l) => new(
        l.Id, l.PurchaseOrderLineId, l.ItemId, l.UnitId, l.Quantity, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Temperature, l.ReceivedOn,
        l.Reference, l.UomFactor, l.StandardQuantity, l.UnitPrice, l.LotId);

    private static ReturnedLineDetail Detail(ReturnedLine l) => new(
        l.Id, l.ReceivedLineId, l.LocationId, l.Sublocation, l.Quantity, l.ReturnedOn, l.Reason, l.ItemId, l.LotId);
}
