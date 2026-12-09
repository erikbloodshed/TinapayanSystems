using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A purchase order as it's kept, and what each step allows (docs/adr/0024).</summary>
public static class PurchaseOrderRules
{
    public const decimal MaxPrice = 9_999_999_999m;

    /// <summary>Whether its lines can still change as typed: a draft, or one declined.</summary>
    public static bool CanEditLines(PurchaseOrderStatus status) => status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Declined;

    /// <summary>Whether its prices can be confirmed: approved and not placed yet. One above its approved price goes back.</summary>
    public static bool CanConfirmPrices(PurchaseOrderStatus status) => status == PurchaseOrderStatus.Approved;

    /// <summary>Whether goods can still come against it.</summary>
    public static bool IsOpen(PurchaseOrderStatus status) => status is PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived;

    /// <summary>Whether a confirmed price is above the one approved, which sends the order back for approval.</summary>
    public static bool NeedsReapproval(IEnumerable<PurchaseOrderLine> lines) => lines.Any(l => l.ApprovedUnitPrice is { } approved && l.UnitPrice > approved);

    /// <summary>The step what has come in leaves a placed order at: received once every line has come in full.</summary>
    public static PurchaseOrderStatus StatusAfterReceiving(IEnumerable<PurchaseOrderLine> lines) =>
        lines.All(l => l.ReceivedStandardQuantity >= l.StandardQuantity) ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartlyReceived;

    /// <summary>What's still to come on a line, in standard units; none once it's come in full.</summary>
    public static decimal Remaining(PurchaseOrderLine line) => Math.Max(0m, line.StandardQuantity - line.ReceivedStandardQuantity);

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
        if (order.Lines.Count == 0)
        {
            throw new BusinessRuleException("A purchase order needs a line: the item to order.");
        }

        if (order.ExpectedOn is { } expected && expected < order.OrderedOn)
        {
            throw new BusinessRuleException("The delivery can't be expected before the order.");
        }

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

            if (line.UnitPrice is < 0m or > MaxPrice)
            {
                throw new BusinessRuleException($"{at}: a price can't be below 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.UnitPrice = Math.Round(line.UnitPrice, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.UomFactor = factor;
            line.StandardQuantity = UnitConversionRules.ToStandard(line.Quantity, factor);
        }

        if (order.Lines.GroupBy(l => l.ItemId).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new BusinessRuleException($"{items[twice.Key].Name} is on two lines. Put it on one.");
        }
    }

    /// <summary>The order's total: each line's quantity times its price, to the centavo, half away from zero.</summary>
    public static decimal Total(IEnumerable<PurchaseOrderLine> lines) =>
        Math.Round(lines.Sum(l => l.Quantity * l.UnitPrice), 2, MidpointRounding.AwayFromZero);
}

/// <summary>Reorder Stock's figures for one item (TinapayanHub's ReorderSuggestions).</summary>
public static class ReorderRules
{
    /// <summary>
    /// Whether the item is due: its on hand, less what approved requisitions haven't taken yet, plus what's on order, is at or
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
