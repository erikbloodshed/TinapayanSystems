using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>What a purchase order's lines need of their items (the receiving rules): their names, expiry, and units' factors.</summary>
public sealed record ReceivingItem(int Id, string Name, bool TracksExpiry, IReadOnlyDictionary<int, decimal> FactorsByUnit, string StandardUnit);

/// <summary>An order line as Auto Fill sees it: what's still to come of it, in standard units, and its unit's factor.</summary>
public readonly record struct OrderLineToCome(int LineId, decimal Remaining, decimal UomFactor);

/// <summary>
/// What came in on a purchase order (docs/adr/0045): each line brings in one of the order's lines, as its item, in one of
/// that item's units, and keeps its order line's price after discount. The tab's Save settles stock with these lines, so
/// they're checked whole on every save, whether they're new or were saved before. More than is still to come is taken, the
/// tab having warned of it (<see cref="Over"/>).
/// </summary>
public static class PurchaseOrderReceivingRules
{
    public const decimal MinTemperature = -60m;
    public const decimal MaxTemperature = 100m;

    /// <summary>
    /// Trims and checks <paramref name="lines"/> against <paramref name="order"/>, in order, refusing with why: each line
    /// names a line of the order and its item, counts in one of the item's units, above 0, where it's put away, with an
    /// expiry where the item expires; each takes its standard quantity, its order line's price after discount, and its
    /// place in the table. What's typed to 4 places in a unit what's to come doesn't divide into is all of it. A line in
    /// <paramref name="kept"/> (by its id) still of the item and in the unit it came in under keeps that unit's factor as it
    /// came in, whatever the item's units are now (docs/adr/0044), as a line of the order does.
    /// </summary>
    public static void Normalize(
        PurchaseOrder order, IReadOnlyList<ReceivedLine> lines, IReadOnlyDictionary<int, ReceivingItem> items,
        IReadOnlyDictionary<int, (int ItemId, int UnitId, decimal Factor)>? kept = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(items);
        for (var i = 0; i < lines.Count; i++)
        {
            Normalize(order, lines[i], items, $"Line {i + 1}", kept);
            lines[i].SortOrder = i + 1;
        }

        foreach (var orderLine in order.Lines)
        {
            var of = lines.Where(l => l.PurchaseOrderLineId == orderLine.Id).ToList();
            var gap = orderLine.StandardQuantity - of.Sum(l => l.StandardQuantity);
            if (of.Count > 0 && gap != 0m && Math.Abs(gap) <= of.Sum(l => UnitConversionRules.RoundingOf(l.UomFactor)))
            {
                // What's ordered typed in a unit it doesn't divide into (11 pcs as 3.6667 packs of 3) is all of it.
                of[^1].StandardQuantity += gap;
            }
        }
    }

    private static void Normalize(
        PurchaseOrder order, ReceivedLine line, IReadOnlyDictionary<int, ReceivingItem> items, string at,
        IReadOnlyDictionary<int, (int ItemId, int UnitId, decimal Factor)>? kept)
    {
        if (order.Lines.FirstOrDefault(o => o.Id == line.PurchaseOrderLineId) is not { } orderLine)
        {
            throw new BusinessRuleException($"{at}: pick the line of {order.Number} it brings in.");
        }

        if (!items.TryGetValue(line.ItemId, out var item) || orderLine.ItemId != line.ItemId)
        {
            throw new BusinessRuleException($"{at}: it isn't the item on that line of {order.Number}.");
        }

        var factor =
            kept is not null && line.Id != 0 && kept.TryGetValue(line.Id, out var came) && (came.ItemId, came.UnitId) == (line.ItemId, line.UnitId)
                ? came.Factor
                : item.FactorsByUnit.TryGetValue(line.UnitId, out var ofItem) ? ofItem
                : throw new BusinessRuleException($"{at}: {item.Name} isn't counted in that unit. Pick one of its own.");

        if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
        {
            throw new BusinessRuleException($"{at}: type how much of {item.Name} came, above 0.");
        }

        if (line.LocationId <= 0)
        {
            throw new BusinessRuleException($"{at}: pick where {item.Name} is put away.");
        }

        if (line.Temperature is < MinTemperature or > MaxTemperature)
        {
            throw new BusinessRuleException($"{at}: a temperature is from {MinTemperature} to {MaxTemperature} °C.");
        }

        if (item.TracksExpiry && line.ExpiryDate is null)
        {
            throw new BusinessRuleException($"{at}: {item.Name} expires. Type its lot's expiry date.");
        }

        line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        line.UomFactor = factor;
        line.StandardQuantity = UnitConversionRules.ToStandard(line.Quantity, factor);
        line.LotNumber = TextRules.Optional(line.LotNumber, StockLot.LotNumberMaxLength, $"{at}'s lot number") ?? string.Empty;
        line.Sublocation = LocationRules.StoredSublocation(line.Sublocation);
        line.Reference = TextRules.Optional(line.Reference, ReceivedLine.ReferenceMaxLength, $"{at}'s delivery receipt number");
        line.ExpiryDate = item.TracksExpiry ? line.ExpiryDate : null;
        line.UnitPrice = UnitPriceOf(orderLine, factor);
    }

    /// <summary>
    /// What <paramref name="typed"/> brings in over what's still to come of each order line (standard units), in the order
    /// line's unit, as the Receive tab warns of it; what's within rounding of it passed over.
    /// </summary>
    public static IReadOnlyList<(int LineId, decimal Quantity)> Over(IEnumerable<OrderLineToCome> lines, IEnumerable<(int OrderLineId, decimal StandardQuantity)> typed)
    {
        var byLine = typed.GroupBy(t => t.OrderLineId).ToDictionary(g => g.Key, g => (Sum: g.Sum(t => t.StandardQuantity), Count: g.Count()));
        return [.. lines
            .Where(l => byLine.ContainsKey(l.LineId))
            .Select(l => (l.LineId, l.UomFactor, Over: byLine[l.LineId].Sum - l.Remaining, Slack: byLine[l.LineId].Count * UnitConversionRules.RoundingOf(l.UomFactor)))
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
    /// (standard units), in the order line's unit; a line with nothing left passed over.
    /// </summary>
    public static IReadOnlyList<(int LineId, decimal Quantity)> ToFill(IEnumerable<OrderLineToCome> lines, IEnumerable<(int OrderLineId, decimal StandardQuantity)> typed)
    {
        var already = typed.GroupBy(t => t.OrderLineId).ToDictionary(g => g.Key, g => g.Sum(t => t.StandardQuantity));
        return [.. lines
            .Select(l => (l.LineId, l.UomFactor, Left: l.Remaining - already.GetValueOrDefault(l.LineId)))
            .Where(x => x.Left > 0m)
            .Select(x => (x.LineId, InOrderUnit(x.UomFactor, x.Left)))];
    }

    /// <summary>A lot with no number of the supplier's is named after its order and its line: PO-2026-0001/2.</summary>
    public static string LotNumberFor(string orderNumber, int sortOrder) => $"{orderNumber}/{sortOrder}";

    private static decimal InOrderUnit(decimal factor, decimal standard) =>
        factor <= 0m ? standard : Math.Round(standard / factor, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
}
