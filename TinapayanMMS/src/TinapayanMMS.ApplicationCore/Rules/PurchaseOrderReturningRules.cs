using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// A receipt line of a purchase order whose goods can still go back: its receipt, the order line it brought in, its item
/// and lot, and how much of what it accepted hasn't gone back yet, in standard units.
/// </summary>
public sealed record ReturnableReceiptLine(int ReceiptLineId, string ReceiptNumber, int PurchaseOrderLineId, int ItemId, int LotId, string LotNumber, decimal Left);

/// <summary>
/// Returning on a purchase order's Return tab (docs/adr/0027): each line takes back goods one of the order's receipt lines
/// accepted, from a place its lot is at, never more of a receipt line than came on it and hasn't gone back. What goes back
/// doesn't make the order still to come again.
/// </summary>
public static class PurchaseOrderReturningRules
{
    /// <summary>Goods can go back on it: something has come against it, at a step past placing.</summary>
    public static bool CanReturn(PurchaseOrderStatus status) =>
        status is PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort;

    /// <summary>
    /// Checks the lines of a return made on <paramref name="order"/>: each names a receipt line it can take back from, at a
    /// place, and an amount above 0, rounded; each takes its item and lot from its receipt line; and what goes back of a
    /// receipt line comes to no more than its <see cref="ReturnableReceiptLine.Left"/>.
    /// </summary>
    public static void Check(
        PurchaseOrder order, SupplierReturn supplierReturn, IReadOnlyDictionary<int, ReturnableReceiptLine> returnable, IReadOnlyDictionary<int, ReceivingItem> items)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(supplierReturn);
        ArgumentNullException.ThrowIfNull(returnable);
        ArgumentNullException.ThrowIfNull(items);
        for (var i = 0; i < supplierReturn.Lines.Count; i++)
        {
            var line = supplierReturn.Lines[i];
            line.SortOrder = i + 1;
            if (line.ReceiptLineId is not { } id || !returnable.TryGetValue(id, out var from))
            {
                throw new BusinessRuleException($"Line {i + 1}: pick the lot of {order.Number} that goes back.");
            }

            if (line.LocationId <= 0)
            {
                throw new BusinessRuleException($"Line {i + 1}: pick the place it goes back from.");
            }

            if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"Line {i + 1}: type how much goes back, above 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.Sublocation = LocationRules.StoredSublocation(line.Sublocation);
            (line.ItemId, line.LotId) = (from.ItemId, from.LotId);
        }

        foreach (var byReceiptLine in supplierReturn.Lines.GroupBy(l => l.ReceiptLineId!.Value))
        {
            var from = returnable[byReceiptLine.Key];
            if (byReceiptLine.Sum(l => l.Quantity) > from.Left)
            {
                var item = items.GetValueOrDefault(from.ItemId);
                throw new BusinessRuleException(
                    $"Only {from.Left:#,0.####} {item?.StandardUnit} of {item?.Name ?? "the item"} lot {from.LotNumber} came on {from.ReceiptNumber} "
                    + "and hasn't gone back.");
            }
        }
    }

    /// <summary>What's left to go back of a receipt line that accepted <paramref name="accepted"/> once <paramref name="returned"/> has.</summary>
    public static decimal Left(decimal accepted, decimal returned) => Math.Max(0m, accepted - returned);
}
