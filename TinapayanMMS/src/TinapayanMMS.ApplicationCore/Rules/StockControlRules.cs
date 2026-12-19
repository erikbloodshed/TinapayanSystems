using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// Stock Control's rules (docs/adr/0022, 0024): what a wastage report's or adjustment's line must have, and the movements
/// a posted adjustment, a completed count and a posted transfer make.
/// </summary>
public static class StockControlRules
{
    /// <summary>
    /// Why a non-stocked item (docs/adr/0047) opens no lot: nothing of it is kept, so an adjustment or the opening stock
    /// brings none in.
    /// </summary>
    public static string NotStockedText(string itemName) =>
        $"{itemName} isn't stocked, so no stock of it comes in: make it a stocked item on Items first.";

    /// <summary>
    /// Puts a line's change to 4 decimals, then says what's wrong with it, if anything: wastage takes an existing lot out,
    /// with a reason; an adjustment changes a lot either way, and a new lot, named by its number (and expiry, for an item
    /// that tracks it), only brings stock in.
    /// </summary>
    public static string? Check(AdjustmentKind kind, StockAdjustmentLine line, bool tracksExpiry)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.Change = Math.Round(line.Change, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        line.LotNumber = line.LotNumber.Trim();
        line.Sublocation = line.Sublocation.Trim();
        var at = $"Line {line.SortOrder}";
        if (line.ItemId <= 0 || line.LocationId <= 0 || (line.LotId is null && kind == AdjustmentKind.Wastage))
        {
            return $"{at}: pick the item and the lot, at its place.";
        }

        if (Math.Abs(line.Change) > ItemRules.MaxQuantity)
        {
            return $"{at}: that quantity is too large.";
        }

        if (kind == AdjustmentKind.Wastage)
        {
            line.Change = -Math.Abs(line.Change);
            return line.Change == 0m ? $"{at}: type how much was wasted, above 0."
                : line.WastageReason is null ? $"{at}: pick why it was wasted."
                : null;
        }

        line.WastageReason = null;
        if (line.Change == 0m)
        {
            return $"{at}: type the new quantity or the difference; it can't be no change.";
        }

        if (line.LotId is null)
        {
            if (line.Change < 0m)
            {
                return $"{at}: a new lot only brings stock in. Pick the lot to take stock from.";
            }

            if (line.LotNumber.Length == 0 || line.LotNumber.Length > StockLot.LotNumberMaxLength)
            {
                return $"{at}: type the new lot's number, at most {StockLot.LotNumberMaxLength} characters.";
            }

            if (tracksExpiry && line.ExpiryDate is null)
            {
                return $"{at}: the item tracks expiry, so type the new lot's expiry.";
            }
        }

        return null;
    }

    /// <summary>The movement a posted adjustment's line makes: out of its place when it's below 0, into it when above.</summary>
    public static StockPosting Posting(StockAdjustment adjustment, StockAdjustmentLine line, int lotId)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        ArgumentNullException.ThrowIfNull(line);
        var place = new StockPlace(line.LocationId, line.Sublocation);
        var (type, series) = adjustment.Kind == AdjustmentKind.Wastage
            ? (StockMovementType.Wastage, FormNumbers.Wastage)
            : (StockMovementType.Adjustment, FormNumbers.Adjustments);
        return new StockPosting(
            type, line.ItemId, lotId, Math.Abs(line.Change), line.Change < 0m ? place : null, line.Change > 0m ? place : null,
            series, adjustment.Id, adjustment.Number ?? string.Empty, Remarks: line.WastageReason?.ToString() ?? adjustment.Remarks);
    }

    /// <summary>
    /// The movement a completed count's line makes: what was counted less what was there when the count started, so issuing
    /// can go on during the count; none for a line not counted or counted as it was.
    /// </summary>
    public static StockPosting? Posting(CountSheet sheet, CountSheetLine line)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(line);
        if (line.Counted is not { } counted || counted == (line.Snapshot ?? 0m))
        {
            return null;
        }

        var difference = counted - (line.Snapshot ?? 0m);
        var place = new StockPlace(line.LocationId, line.Sublocation);
        return new StockPosting(
            StockMovementType.Count, line.ItemId, line.LotId, Math.Abs(difference), difference < 0m ? place : null, difference > 0m ? place : null,
            FormNumbers.CountSheets, sheet.Id, sheet.Number);
    }

    /// <summary>The movement a posted transfer's line makes, from its place to the other.</summary>
    public static StockPosting Posting(StockTransfer transfer, StockTransferLine line)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        ArgumentNullException.ThrowIfNull(line);
        return new StockPosting(
            StockMovementType.Transfer, line.ItemId, line.LotId, line.Quantity, new StockPlace(line.FromLocationId, line.FromSublocation),
            new StockPlace(line.ToLocationId, line.ToSublocation), FormNumbers.Transfers, transfer.Id, transfer.Number ?? string.Empty, Remarks: transfer.Remarks);
    }

    /// <summary>A transfer's line's fault, if any: a lot and two different places, and a quantity above 0.</summary>
    public static string? Check(StockTransferLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        line.FromSublocation = line.FromSublocation.Trim();
        line.ToSublocation = line.ToSublocation.Trim();
        var at = $"Line {line.SortOrder}";
        return line.ItemId <= 0 || line.LotId <= 0 || line.FromLocationId <= 0 ? $"{at}: pick the item and the lot, at its place."
            : line.ToLocationId <= 0 ? $"{at}: pick where it goes."
            : line.ToLocationId == line.FromLocationId && string.Equals(line.ToSublocation, line.FromSublocation, StringComparison.OrdinalIgnoreCase)
                ? $"{at}: it goes to the place it's already at. Pick another location or shelf."
            : line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity ? $"{at}: type how much moves, above 0."
            : null;
    }
}
