using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A purchase order as it's kept, and what each step allows (docs/adr/0024, docs/adr/0041).</summary>
public static class PurchaseOrderRules
{
    public const decimal MaxPrice = 9_999_999_999m;

    /// <summary>Refuses a delivery expected before the day it was ordered.</summary>
    public static void EnsureExpectedAfterOrdered(PurchaseOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.ExpectedOn is { } expected && expected < order.OrderedOn)
        {
            throw new BusinessRuleException("The delivery can't be expected before the order.");
        }
    }

    /// <summary>
    /// The step an order stored at <paramref name="stored"/> is at: one from before orders were open once saved (a draft,
    /// submitted, approved or declined) is open (docs/adr/0041), and is stored so at its next save.
    /// </summary>
    public static PurchaseOrderStatus Now(PurchaseOrderStatus stored) => stored switch
    {
        PurchaseOrderStatus.Draft or PurchaseOrderStatus.Submitted or PurchaseOrderStatus.Approved => PurchaseOrderStatus.Placed,
        PurchaseOrderStatus.Declined => PurchaseOrderStatus.Cancelled,
        _ => stored,
    };

    /// <summary>
    /// Whether its lines (items, units, quantities, added or taken away) can still change: open, and no receipt posted
    /// against it, which names its lines.
    /// </summary>
    public static bool CanEditLines(PurchaseOrderStatus status, bool anyReceiptPosted) => status == PurchaseOrderStatus.Placed && !anyReceiptPosted;

    /// <summary>Whether its prices, discounts, expected day, place, reference and remarks can change: open.</summary>
    public static bool CanEditPrices(PurchaseOrderStatus status) => IsOpen(status);

    /// <summary>Whether goods can still come against it.</summary>
    public static bool IsOpen(PurchaseOrderStatus status) => status is PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived;

    /// <summary>
    /// Whether it's completed: everything came (Received), or Complete Order ended it with some still to come (ClosedShort).
    /// The two are one step to the user, Completed; the stored value keeps whether it ended short (docs/adr/0027).
    /// </summary>
    public static bool IsCompleted(PurchaseOrderStatus status) => status is PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort;

    /// <summary>Whether Complete Order ends it short, asking why: some of a line is still to come.</summary>
    public static bool EndsShort(IEnumerable<PurchaseOrderLine> lines) => lines.Any(l => Remaining(l) > 0m);

    /// <summary>
    /// The step an open order is at once goods have come or it's reopened: partly received once anything has come, even
    /// all of it, else placed. Only Complete Order completes it (docs/adr/0027).
    /// </summary>
    public static PurchaseOrderStatus OpenStatus(IEnumerable<PurchaseOrderLine> lines) =>
        lines.Any(l => l.ReceivedStandardQuantity > 0m) ? PurchaseOrderStatus.PartlyReceived : PurchaseOrderStatus.Placed;

    /// <summary>Whether it can be cancelled: open and nothing received into it.</summary>
    public static bool CanCancel(PurchaseOrderStatus status) => status == PurchaseOrderStatus.Placed;

    /// <summary>
    /// The lines of a Receive or Return tab's draft that its Receive or Return posts (docs/adr/0027): those at
    /// <paramref name="posting"/>'s indexes, a row at a time, or all <paramref name="count"/> of them when it's null. In
    /// order, each once.
    /// </summary>
    public static IReadOnlyList<int> PostedLines(int count, IReadOnlyList<int>? posting)
    {
        if (posting is null)
        {
            return [.. Enumerable.Range(0, count)];
        }

        if (posting.Count == 0)
        {
            throw new BusinessRuleException("Pick a line to post.");
        }

        foreach (var index in posting)
        {
            if (index < 0 || index >= count)
            {
                throw new BusinessRuleException($"The tab has no line {index + 1} to post. Open the order again.");
            }
        }

        return [.. posting.Distinct().Order()];
    }

    /// <summary>
    /// How much of an order has come, as a whole percent of what was ordered across its lines (standard units), each line
    /// counted up to what it ordered: "40" of "Received 40% of the order", under the Receive tab's rows.
    /// </summary>
    public static decimal ReceivedPercent(IEnumerable<(decimal Ordered, decimal Received)> lines)
    {
        var all = lines.ToList();
        var ordered = all.Sum(l => l.Ordered);
        return ordered <= 0m ? 0m : Math.Round(all.Sum(l => Math.Min(l.Received, l.Ordered)) * 100m / ordered, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>What's still to come on a line, in standard units; none once it's come in full.</summary>
    public static decimal Remaining(PurchaseOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Remaining(line.StandardQuantity, line.ReceivedStandardQuantity);
    }

    /// <summary>What's still to come of <paramref name="ordered"/> standard units once <paramref name="received"/> have.</summary>
    public static decimal Remaining(decimal ordered, decimal received) => Math.Max(0m, ordered - received);

    /// <summary>Whether it's been open, so goods can have come against it: anything but cancelled.</summary>
    public static bool HasBeenPlaced(PurchaseOrderStatus status) =>
        status is PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort;

    /// <summary>Trims and checks <paramref name="order"/>, its lines in order, as ReceiptRules does a receipt's.</summary>
    public static void Normalize(PurchaseOrder order, IReadOnlyDictionary<int, ReceivingItem> items)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(items);
        if (order.SupplierId <= 0)
        {
            throw new BusinessRuleException("Pick the supplier to order from.");
        }

        order.Remarks = TextRules.Optional(order.Remarks, PurchaseOrder.RemarksMaxLength, "the remarks");
        order.SupplierReference = TextRules.Optional(order.SupplierReference, PurchaseOrder.SupplierReferenceMaxLength, "the supplier's reference");
        if (order.Lines.Count == 0)
        {
            throw new BusinessRuleException("A purchase order needs a line: the item to order.");
        }

        EnsureExpectedAfterOrdered(order);
        for (var i = 0; i < order.Lines.Count; i++)
        {
            var line = order.Lines[i];
            var at = $"Line {i + 1}";
            line.SortOrder = i + 1;
            if (!items.TryGetValue(line.ItemId, out var item))
            {
                throw new BusinessRuleException($"{at}: pick the item.");
            }

            if (!item.FactorsByUnit.TryGetValue(line.UnitId, out var factor))
            {
                throw new BusinessRuleException($"{at}: {item.Name} isn't counted in that unit. Pick one of its own.");
            }

            if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"{at}: type how much of {item.Name} to order, above 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.UomFactor = factor;
            line.StandardQuantity = UnitConversionRules.ToStandard(line.Quantity, factor);
            NormalizePrice(line, at);
        }
    }

    /// <summary>
    /// Checks and rounds a line's price and discount: the price from 0, the discount from 0 to 100% or to the price. An item
    /// may be on several lines (a free one, or at two prices).
    /// </summary>
    public static void NormalizePrice(PurchaseOrderLine line, string at)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.UnitPrice is < 0m)
        {
            throw new BusinessRuleException($"{at}: a price can't be below 0.");
        }

        if (line.UnitPrice is > MaxPrice)
        {
            throw new BusinessRuleException($"{at}: a price can't be above 9,999,999,999.");
        }

        line.UnitPrice = Math.Round(line.UnitPrice, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        line.Discount = Math.Round(line.Discount, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        if (line.Discount < 0m)
        {
            throw new BusinessRuleException($"{at}: a discount can't be below 0.");
        }

        if (line.IsDiscountPercent ? line.Discount > 100m : line.Discount > line.UnitPrice)
        {
            throw new BusinessRuleException(line.IsDiscountPercent
                ? $"{at}: a discount can't be above 100%."
                : $"{at}: a discount off each unit can't be above its price.");
        }
    }
}

/// <summary>Reorder Stock's figures for one item (TinapayanHub's ReorderSuggestions).</summary>
public static class ReorderRules
{
    /// <summary>
    /// Whether the item is due: its on hand, less what requisitions partly released haven't taken yet, plus what's on order, is at or
    /// below its reorder point. An item with no reorder point is never due.
    /// </summary>
    public static bool IsDue(decimal onHand, decimal committed, decimal onOrder, decimal? reorderPoint) =>
        reorderPoint is { } point && onHand - committed + onOrder <= point;

    /// <summary>
    /// How many purchasing units to order: the reorder quantity (or, with none, what brings it back above its reorder point),
    /// rounded up to whole purchasing units; at least one.
    /// </summary>
    public static decimal Suggest(decimal onHand, decimal committed, decimal onOrder, decimal reorderPoint, decimal? reorderQuantity, decimal purchasingFactor)
    {
        var wanted = reorderQuantity is > 0m ? reorderQuantity.Value : reorderPoint - (onHand - committed + onOrder);
        var factor = purchasingFactor > 0m ? purchasingFactor : 1m;
        return Math.Max(1m, Math.Ceiling(wanted / factor));
    }
}
