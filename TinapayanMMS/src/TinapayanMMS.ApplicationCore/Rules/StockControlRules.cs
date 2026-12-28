using System.Globalization;
using Tinapayan.Shared.Core.Rules;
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
    /// Why a non-stocked item (docs/adr/0047) takes no stock in: nothing of it is kept, so an adjustment or the opening stock
    /// brings none in.
    /// </summary>
    public static string NotStockedText(string itemName) =>
        $"{itemName} isn't stocked, so no stock of it comes in: make it a stocked item on Items first.";

    /// <summary>
    /// Puts a line's change to 4 decimals, then says what's wrong with it, if anything: wastage takes stock out of a place,
    /// with a reason; an adjustment changes a place's stock either way (docs/adr/0049).
    /// </summary>
    public static string? Check(AdjustmentKind kind, StockAdjustmentLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.Change = Math.Round(line.Change, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        line.Sublocation = line.Sublocation.Trim();
        var at = $"Line {line.SortOrder}";
        if (line.ItemId <= 0 || line.LocationId <= 0)
        {
            return $"{at}: select the item and its place.";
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
        return line.Change == 0m ? $"{at}: type the new quantity or the difference; it can't be no change." : null;
    }

    /// <summary>The movement a posted adjustment's line makes: out of its place when it's below 0, into it when above.</summary>
    public static StockPosting Posting(StockAdjustment adjustment, StockAdjustmentLine line)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        ArgumentNullException.ThrowIfNull(line);
        var place = new StockPlace(line.LocationId, line.Sublocation);
        var (type, series) = adjustment.Kind == AdjustmentKind.Wastage
            ? (StockMovementType.Wastage, FormNumbers.Wastage)
            : (StockMovementType.Adjustment, FormNumbers.Adjustments);
        return new StockPosting(
            type, line.ItemId, Math.Abs(line.Change), line.Change < 0m ? place : null, line.Change > 0m ? place : null,
            series, adjustment.Id, adjustment.Number ?? string.Empty, Remarks: line.WastageReason?.ToString() ?? adjustment.Remarks);
    }

    /// <summary>
    /// What was counted in standard units (docs/adr/0060): the packs, each worth <paramref name="factor"/>, and what was loose; null
    /// with neither typed, and one alone counts as it is.
    /// </summary>
    public static decimal? CountedOf(decimal? packs, decimal? loose, decimal factor) =>
        packs is null && loose is null ? null : UnitConversionRules.ToStandard(packs ?? 0m, factor) + (loose ?? 0m);

    /// <summary>Refuses a count finished before the day it's of, or after today.</summary>
    public static void EnsureCompletedOn(DateOnly countedOn, DateOnly completedOn, DateOnly today)
    {
        if (completedOn > today)
        {
            throw new BusinessRuleException($"Date Completed can't be after today, {DayText(today)}.");
        }

        if (completedOn < countedOn)
        {
            throw new BusinessRuleException($"Date Completed can't be before Counted, {DayText(countedOn)}.");
        }
    }

    private static string DayText(DateOnly day) => day.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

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
            StockMovementType.Count, line.ItemId, Math.Abs(difference), difference < 0m ? place : null, difference > 0m ? place : null,
            FormNumbers.CountSheets, sheet.Id, sheet.Number);
    }

    /// <summary>The movement a posted transfer's line makes, from its place to the other.</summary>
    public static StockPosting Posting(StockTransfer transfer, StockTransferLine line)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        ArgumentNullException.ThrowIfNull(line);
        return new StockPosting(
            StockMovementType.Transfer, line.ItemId, line.Quantity, new StockPlace(line.FromLocationId, line.FromSublocation),
            new StockPlace(line.ToLocationId, line.ToSublocation), FormNumbers.Transfers, transfer.Id, transfer.Number ?? string.Empty, Remarks: transfer.Remarks);
    }

    /// <summary>A transfer's line's fault, if any: an item and two different places, and a quantity above 0.</summary>
    public static string? Check(StockTransferLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        line.FromSublocation = line.FromSublocation.Trim();
        line.ToSublocation = line.ToSublocation.Trim();
        var at = $"Line {line.SortOrder}";
        return line.ItemId <= 0 || line.FromLocationId <= 0 ? $"{at}: select the item and the place it's at."
            : line.ToLocationId <= 0 ? $"{at}: pick where it goes."
            : line.ToLocationId == line.FromLocationId && string.Equals(line.ToSublocation, line.FromSublocation, StringComparison.OrdinalIgnoreCase)
                ? $"{at}: it goes to the place it's already at. Select another location or shelf."
            : line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity ? $"{at}: type how much moves, above 0."
            : null;
    }
}
