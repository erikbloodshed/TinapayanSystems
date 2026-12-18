using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// A received line of a purchase order whose goods can still go back: the line, where it sits in the Receive tab, its item
/// and lot, and how much of what came on it hasn't gone back yet, in standard units.
/// </summary>
public sealed record ReturnableLine(int ReceivedLineId, int At, int PurchaseOrderLineId, int ItemId, int LotId, string LotNumber, decimal Came);

/// <summary>
/// What went back to the supplier from a purchase order (docs/adr/0045): each line takes back goods one of the order's
/// received lines brought in, from a place its lot is at, never more than came on that line and hasn't gone back. What goes
/// back doesn't make the order still to come again. The tab's Save settles stock with these lines, so they're checked whole
/// on every save.
/// </summary>
public static class PurchaseOrderReturningRules
{
    /// <summary>Goods can go back on it: something has come against it, at a step past placing.</summary>
    public static bool CanReturn(PurchaseOrderStatus status) =>
        status is PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort;

    /// <summary>
    /// Trims and checks <paramref name="lines"/>, in order, refusing with why: each names a received line it takes back
    /// from, a place, and an amount above 0, rounded; each takes its item, lot and place in the table from it; and what
    /// goes back of a received line comes to no more than the <see cref="ReturnableLine.Came"/> in on it.
    /// </summary>
    public static void Normalize(
        IReadOnlyList<ReturnedLine> lines, IReadOnlyDictionary<int, ReturnableLine> returnable, IReadOnlyDictionary<int, ReceivingItem> items)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(returnable);
        ArgumentNullException.ThrowIfNull(items);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var at = $"Line {i + 1}";
            line.SortOrder = i + 1;
            if (!returnable.TryGetValue(line.ReceivedLineId, out var from))
            {
                throw new BusinessRuleException($"{at}: pick the lot that goes back.");
            }

            if (line.LocationId <= 0)
            {
                throw new BusinessRuleException($"{at}: pick the place it goes back from.");
            }

            if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"{at}: type how much goes back, above 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.Sublocation = LocationRules.StoredSublocation(line.Sublocation);
            line.Reason = TextRules.Optional(line.Reason, ReturnedLine.ReasonMaxLength, $"why {at.ToLowerInvariant()} goes back");
            (line.ItemId, line.LotId) = (from.ItemId, from.LotId);
        }

        foreach (var byLine in lines.GroupBy(l => l.ReceivedLineId))
        {
            var from = returnable[byLine.Key];
            if (byLine.Sum(l => l.Quantity) > from.Came)
            {
                var item = items.GetValueOrDefault(from.ItemId);
                throw new BusinessRuleException(
                    $"Only {from.Came:#,0.####} {item?.StandardUnit} of {item?.Name ?? "the item"} lot {from.LotNumber} came in on line {from.At}: "
                    + "no more than that goes back.");
            }
        }
    }

    /// <summary>What's left to go back of a received line that brought in <paramref name="came"/> once <paramref name="returned"/> has.</summary>
    public static decimal Left(decimal came, decimal returned) => Math.Max(0m, came - returned);
}
