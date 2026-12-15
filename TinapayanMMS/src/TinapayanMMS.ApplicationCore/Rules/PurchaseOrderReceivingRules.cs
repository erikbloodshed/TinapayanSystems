using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// Receiving on a purchase order's Receive tab (docs/adr/0027): each line brings in one of the order's lines, as its item,
/// and keeps its order line's price after discount, in its own unit. More than is still to come is accepted, the Receive
/// tab having warned of it (<see cref="Over"/>).
/// </summary>
public static class PurchaseOrderReceivingRules
{
    /// <summary>
    /// Checks a receipt normalized by ReceiptRules against <paramref name="order"/>, its lines' prices set: each line
    /// names an order line of its item. What's typed to 4 places in a unit what's to come doesn't divide into is all of it.
    /// </summary>
    public static void Check(PurchaseOrder order, Receipt receipt)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(receipt);
        for (var i = 0; i < receipt.Lines.Count; i++)
        {
            var line = receipt.Lines[i];
            if (line.PurchaseOrderLineId is not { } id || order.Lines.FirstOrDefault(o => o.Id == id) is not { } orderLine)
            {
                throw new BusinessRuleException($"Line {i + 1}: pick the line of {order.Number} it brings in.");
            }

            if (orderLine.ItemId != line.ItemId)
            {
                throw new BusinessRuleException($"Line {i + 1}: it isn't the item on that line of {order.Number}.");
            }

            line.UnitPrice = UnitPriceOf(orderLine, line.UomFactor);
        }

        foreach (var orderLine in order.Lines)
        {
            var lines = receipt.Lines.Where(l => l.PurchaseOrderLineId == orderLine.Id && !l.IsRejected).ToList();
            var gap = PurchaseOrderRules.Remaining(orderLine) - lines.Sum(l => l.StandardQuantity);
            if (lines.Count > 0 && gap != 0m && Math.Abs(gap) <= lines.Sum(l => RoundingOf(l.UomFactor)))
            {
                // What's to come typed in a unit it doesn't divide into (11 pcs as 3.6667 packs of 3) is all of it.
                lines[^1].StandardQuantity += gap;
            }
        }
    }

    /// <summary>
    /// What <paramref name="typed"/> brings in over what's still to come of each order line (standard units, rejected
    /// lines left out), in the order line's unit, as the Receive tab warns of it; what's within rounding of it passed over.
    /// </summary>
    public static IReadOnlyList<(int LineId, decimal Quantity)> Over(IEnumerable<OrderLineToCome> lines, IEnumerable<(int OrderLineId, decimal StandardQuantity)> typed)
    {
        var byLine = typed.GroupBy(t => t.OrderLineId).ToDictionary(g => g.Key, g => (Sum: g.Sum(t => t.StandardQuantity), Count: g.Count()));
        return [.. lines
            .Where(l => byLine.ContainsKey(l.LineId))
            .Select(l => (l.LineId, l.UomFactor, Over: byLine[l.LineId].Sum - l.Remaining, Slack: byLine[l.LineId].Count * RoundingOf(l.UomFactor)))
            .Where(x => x.Over > x.Slack)
            .Select(x => (x.LineId, InOrderUnit(x.UomFactor, x.Over)))];
    }

    /// <summary>One of a unit <paramref name="factor"/> standard units big, at its order line's price after discount.</summary>
    public static decimal UnitPriceOf(PurchaseOrderLine orderLine, decimal factor)
    {
        ArgumentNullException.ThrowIfNull(orderLine);
        return UnitConversionRules.Rescale(PurchaseOrderTotals.NetUnitPrice(orderLine), orderLine.UomFactor, factor);
    }

    /// <summary>
    /// Auto Fill's lines: for each order line, what's still to come less what <paramref name="typed"/> already brings in
    /// (standard units, rejected lines left out), in the order line's unit; a line with nothing left passed over.
    /// </summary>
    public static IReadOnlyList<(int LineId, decimal Quantity)> ToFill(IEnumerable<OrderLineToCome> lines, IEnumerable<(int OrderLineId, decimal StandardQuantity)> typed)
    {
        var already = typed.GroupBy(t => t.OrderLineId).ToDictionary(g => g.Key, g => g.Sum(t => t.StandardQuantity));
        return [.. lines
            .Select(l => (l.LineId, l.UomFactor, Left: l.Remaining - already.GetValueOrDefault(l.LineId)))
            .Where(x => x.Left > 0m)
            .Select(x => (x.LineId, InOrderUnit(x.UomFactor, x.Left)))];
    }

    // How far from what was meant a quantity typed to 4 places in a unit worth factor standard units can come, once in
    // standard units: half a step in its unit, and half a step more as it's rounded.
    private static decimal RoundingOf(decimal factor) => 0.00005m * Math.Max(factor, 0m) + 0.00005m;

    private static decimal InOrderUnit(decimal factor, decimal standard) =>
        factor <= 0m ? standard : Math.Round(standard / factor, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
}

/// <summary>An order line as Auto Fill sees it: what's still to come of it, in standard units, and its unit's factor.</summary>
public readonly record struct OrderLineToCome(int LineId, decimal Remaining, decimal UomFactor);
