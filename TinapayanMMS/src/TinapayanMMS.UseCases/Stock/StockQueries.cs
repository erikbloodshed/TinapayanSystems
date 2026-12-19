using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases.Stock;

/// <summary>A lot's stock at a place, with how it stands against its expiry (docs/adr/0023).</summary>
/// <param name="LocationId">Where it is, with <paramref name="Sublocation"/>: the place <paramref name="Place"/> names (0 from an older server).</param>
public sealed record StockLotLine(
    int LotId, string LotNumber, DateOnly? ExpiryDate, DateOnly ReceivedOn, string Place, decimal Quantity, ExpiryState Expiry, int LocationId = 0, string Sublocation = "");

/// <summary>An item's Stock tab: its lots by place, earliest expiry first, and the total.</summary>
public sealed record ItemStock(IReadOnlyList<StockLotLine> Lots, decimal Total);

/// <summary>
/// A line of an item's stock card: a movement, what came in or went out, and the balance after it; the purchase order it
/// came in on or went back to its supplier on.
/// </summary>
public sealed record StockCardLine(
    long Id, DateTime OccurredAt, StockMovementType Type, string FormType, int FormId, string FormNumber, string LotNumber,
    decimal In, decimal Out, decimal Balance, string? From, string? To, string? Department, string User, int? PurchaseOrderId = null);

/// <summary>An item's stock as the Items screen shows it, with Items' View right.</summary>
public interface IStockQueries
{
    Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>The item's movements, oldest first, each with the running balance after it.</summary>
    Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStockQueries"/>
internal sealed class StockQueries(IStockReads reads, IStoresSettingsRepository settings, ICurrentUser current, TimeProvider clock) : IStockQueries
{
    public async Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        var near = (await settings.GetAsync(cancellationToken)).NearExpiryDays;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var lots = (await reads.LotsOfAsync(itemId, cancellationToken))
            .Select(l => new StockLotLine(
                l.LotId, l.LotNumber, l.ExpiryDate, l.ReceivedOn, l.Sublocation.Length == 0 ? l.Location : $"{l.Location}/{l.Sublocation}", l.Quantity,
                StockRules.StateOf(l.ExpiryDate, today, near), l.LocationId, l.Sublocation))
            .ToList();
        return new(lots, lots.Sum(l => l.Quantity));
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
            lines.Add(new(m.Id, m.OccurredAt, m.Type, m.FormType, m.FormId, m.FormNumber, m.LotNumber, into, outOf, balance, m.From, m.To, m.Department, m.UserName, m.PurchaseOrderId));
        }

        return lines;
    }
}
