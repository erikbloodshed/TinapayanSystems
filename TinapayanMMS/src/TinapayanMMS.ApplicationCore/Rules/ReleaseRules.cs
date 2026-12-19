using TinapayanMMS.ApplicationCore.Interfaces;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A place proposed for a release: how much to take from it, and whether it's away from where it's issued from.</summary>
public sealed record PlacePick(StockAtPlace Place, decimal Quantity, bool IsElsewhere);

/// <summary>How a release takes an item from its places (docs/adr/0049), adapted from TinapayanHub's pick suggestions.</summary>
public static class ReleaseRules
{
    /// <summary>
    /// The places to take <paramref name="needed"/> of an item from, in standard units: those where it's issued from first,
    /// then elsewhere (flagged); within each, the item's own shelf first, then the most there. A shortage leaves the rest
    /// untaken: the picks add up to less than what's needed.
    /// </summary>
    public static IReadOnlyList<PlacePick> ProposePlaces(
        IEnumerable<StockAtPlace> places, int issueFromLocationId, string defaultSublocation, decimal needed)
    {
        ArgumentNullException.ThrowIfNull(places);
        var picks = new List<PlacePick>();
        var left = needed;
        var ordered = places
            .Where(p => p.Quantity > 0m)
            .OrderBy(p => p.LocationId != issueFromLocationId)
            .ThenBy(p => !string.Equals(p.Sublocation, defaultSublocation, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(p => p.Quantity)
            .ThenBy(p => p.Location, StringComparer.CurrentCulture)
            .ThenBy(p => p.Sublocation, StringComparer.CurrentCulture);
        foreach (var place in ordered)
        {
            if (left <= 0m)
            {
                break;
            }

            var take = Math.Min(left, place.Quantity);
            picks.Add(new PlacePick(place, take, place.LocationId != issueFromLocationId));
            left -= take;
        }

        return picks;
    }
}
