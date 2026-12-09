using TinapayanMMS.ApplicationCore.Interfaces;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A lot proposed for a release: how much to take from it, and whether it's away from where it's issued from.</summary>
public sealed record LotPick(LotAtPlace Lot, decimal Quantity, bool IsElsewhere);

/// <summary>How a release takes its lots (docs/adr/0023), adapted from TinapayanHub's pick suggestions.</summary>
public static class ReleaseRules
{
    /// <summary>
    /// The lots to take <paramref name="needed"/> of an item from, in standard units: only lots still in date on
    /// <paramref name="neededOn"/>; those where it's issued from first, then elsewhere (flagged); within each, the earliest
    /// expiry first (a lot with none last), then the earliest received, then the item's own shelf, then the most there. A
    /// shortage leaves the rest untaken: the picks add up to less than what's needed.
    /// </summary>
    public static IReadOnlyList<LotPick> ProposeLots(
        IEnumerable<LotAtPlace> lots, int issueFromLocationId, string defaultSublocation, DateOnly neededOn, decimal needed)
    {
        ArgumentNullException.ThrowIfNull(lots);
        var picks = new List<LotPick>();
        var left = needed;
        var ordered = lots
            .Where(l => l.Quantity > 0m && IsInDate(l.ExpiryDate, neededOn))
            .OrderBy(l => l.LocationId != issueFromLocationId)
            .ThenBy(l => l.ExpiryDate is null)
            .ThenBy(l => l.ExpiryDate)
            .ThenBy(l => l.ReceivedOn)
            .ThenBy(l => !string.Equals(l.Sublocation, defaultSublocation, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(l => l.Quantity);
        foreach (var lot in ordered)
        {
            if (left <= 0m)
            {
                break;
            }

            var take = Math.Min(left, lot.Quantity);
            picks.Add(new LotPick(lot, take, lot.LocationId != issueFromLocationId));
            left -= take;
        }

        return picks;
    }

    /// <summary>Whether a lot can still be used on <paramref name="day"/>: one with no expiry always can.</summary>
    public static bool IsInDate(DateOnly? expiry, DateOnly day) => expiry is not { } date || date >= day;
}
