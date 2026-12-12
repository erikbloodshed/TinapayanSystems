using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// Receiving on a purchase order's Receive tab (docs/adr/0027): each line brings in one of the order's lines, as its item;
/// what's accepted never comes to more than is still to come, so goods over it go on Receiving as a delivery with no
/// order; each line keeps its order line's price after discount, in its own unit.
/// </summary>
public static class PurchaseOrderReceivingRules
{
    /// <summary>
    /// Checks a receipt normalized by ReceiptRules against <paramref name="order"/>, its lines' prices set: each line
    /// names an order line of its item, and the accepted lines of each order line come to no more than is still to come.
    /// </summary>
    public static void Check(PurchaseOrder order, Receipt receipt, IReadOnlyDictionary<int, ReceivingItem> items)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(items);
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
            var accepted = lines.Sum(l => l.StandardQuantity);
            var gap = PurchaseOrderRules.Remaining(orderLine) - accepted;
            if (lines.Count > 0 && gap != 0m && Math.Abs(gap) <= lines.Sum(l => RoundingOf(l.UomFactor)))
            {
                // What's to come typed in a unit it doesn't divide into (11 pcs as 3.6667 packs of 3) is all of it.
                lines[^1].StandardQuantity += gap;
                accepted += gap;
            }

            if (accepted > PurchaseOrderRules.Remaining(orderLine))
            {
                var name = items.TryGetValue(orderLine.ItemId, out var item) ? item.Name : "the item";
                throw new BusinessRuleException(
                    $"Only {InOrderUnit(orderLine, PurchaseOrderRules.Remaining(orderLine)):#,0.####} of the {orderLine.Quantity:#,0.####} of {name} ordered "
                    + $"are still to come on {order.Number}. Receive what's over as a delivery with no order (Receiving).");
            }
        }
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

    private static decimal InOrderUnit(PurchaseOrderLine line, decimal standard) => InOrderUnit(line.UomFactor, standard);

    private static decimal InOrderUnit(decimal factor, decimal standard) =>
        factor <= 0m ? standard : Math.Round(standard / factor, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
}

/// <summary>An order line as Auto Fill sees it: what's still to come of it, in standard units, and its unit's factor.</summary>
public readonly record struct OrderLineToCome(int LineId, decimal Remaining, decimal UomFactor);
