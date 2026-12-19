using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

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

/// <summary>An item's stock as the Items screen shows it, with Items' View right.</summary>
public interface IStockQueries
{
    Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>The item's movements, oldest first, each with the running balance after it.</summary>
    Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken);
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
}
