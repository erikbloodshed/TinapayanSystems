using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Requisitions;

namespace TinapayanMMS.UseCases.Stock;

/// <summary>An item's stock at a place (docs/adr/0049): the location and sublocation, which <paramref name="Place"/> names.</summary>
public sealed record StockPlaceLine(string Place, decimal Quantity, int LocationId, string Sublocation);

/// <summary>An item's Stock tab: its stock at each place, by the places' names, and the total.</summary>
public sealed record ItemStock(IReadOnlyList<StockPlaceLine> Places, decimal Total);

/// <summary>
/// A line of an item's stock card: a movement, what came in or went out, and the balance after it; the purchase order it
/// came in on or went back to its supplier on.
/// </summary>
public sealed record StockCardLine(
    long Id, DateTime OccurredAt, StockMovementType Type, string FormType, int FormId, string FormNumber,
    decimal In, decimal Out, decimal Balance, string? From, string? To, string? Department, string User, int? PurchaseOrderId = null);

/// <summary>
/// A line of an item's Order History: the purchase order or requisition it's on (<see cref="FormType"/> is
/// <see cref="FormNumbers.PurchaseOrders"/> or <see cref="FormNumbers.Requisitions"/>), its number (none for a draft), its
/// day, the supplier or department, its step as the form's screen says it, and the line's quantity in its unit, with a
/// purchase order's price of one.
/// </summary>
public sealed record ItemOrderLine(
    string FormType, int FormId, int LineId, string? Number, DateOnly On, string? Party, string Status, decimal Quantity, string Unit, decimal? UnitPrice);

/// <summary>An item's stock and history as the Items screen shows them, with Items' View right.</summary>
public interface IStockQueries
{
    Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>The item's movements, oldest first, each with the running balance after it.</summary>
    Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>
    /// The purchase orders and requisitions naming the item, a row for each line, oldest first: the purchase orders only
    /// with their own View right, the requisitions only with theirs.
    /// </summary>
    Task<IReadOnlyList<ItemOrderLine>> GetOrderHistoryAsync(int itemId, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStockQueries"/>
internal sealed class StockQueries(IStockReads reads, ICurrentUser current) : IStockQueries
{
    public async Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        var places = (await reads.StockOfAsync(itemId, cancellationToken))
            .Select(p => new StockPlaceLine(p.Place, p.Quantity, p.LocationId, p.Sublocation))
            .ToList();
        return new(places, places.Sum(p => p.Quantity));
    }

    public async Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        var balance = 0m;
        List<StockCardLine> lines = [];
        foreach (var m in await reads.MovementsOfAsync(itemId, cancellationToken))
        {
            // A transfer moves stock within the warehouse: in at one place and out at another, the balance as it was.
            var (into, outOf) = (m.From, m.To) switch
            {
                (null, _) => (m.Quantity, 0m),
                (_, null) => (0m, m.Quantity),
                _ => (0m, 0m),
            };
            balance += into - outOf;
            lines.Add(new(m.Id, m.OccurredAt, m.Type, m.FormType, m.FormId, m.FormNumber, into, outOf, balance, m.From, m.To, m.Department, m.UserName, m.PurchaseOrderId));
        }

        return lines;
    }

    public async Task<IReadOnlyList<ItemOrderLine>> GetOrderHistoryAsync(int itemId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        var rows = await reads.OrdersOfAsync(
            itemId, AccessRules.CanView(current.User, AccessArea.PurchaseOrders), AccessRules.CanView(current.User, AccessArea.Requisitions), cancellationToken);
        return [.. rows.Select(r => new ItemOrderLine(
            r.FormType, r.FormId, r.LineId, r.Number, r.On, r.Party, StatusOf(r), r.Quantity, r.Unit, r.UnitPrice))];
    }

    // The form's step as its own screen says it: a purchase order's "Open" or "Completed", a requisition's "Partly released".
    private static string StatusOf(ItemOrderRow row)
    {
        if (row.OrderStatus is { } order)
        {
            return ReportRules.Words(PurchaseOrderRules.Now(order));
        }

        var words = RequisitionEditor.Words(RequisitionRules.Now(row.RequisitionStatus ?? RequisitionStatus.Draft));
        return string.Concat(words[..1].ToUpperInvariant(), words[1..]);
    }
}
