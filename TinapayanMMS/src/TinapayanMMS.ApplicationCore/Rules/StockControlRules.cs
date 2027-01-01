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
        $"{itemName} is not stocked, so no stock of it is received: make it a stocked item on Items first.";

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
                : line.WastageReason is null ? $"{at}: select why it was wasted."
                : null;
        }

        line.WastageReason = null;
        return line.Change == 0m ? $"{at}: type the new quantity or the difference: it cannot be 0." : null;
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
            throw new BusinessRuleException($"Date Completed cannot be after today, {DayText(today)}.");
        }

        if (completedOn < countedOn)
        {
            throw new BusinessRuleException($"Date Completed cannot be before Counted, {DayText(countedOn)}.");
        }
    }

    private static string DayText(DateOnly day) => day.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    /// <summary>Whether a count sheet's Reopen applies (docs/adr/0065): completed, so locked, or cancelled.</summary>
    public static bool CanReopen(CountSheetStatus status) => status is CountSheetStatus.Completed or CountSheetStatus.Cancelled;

    /// <summary>
    /// What a count still has to put into stock at a place, below 0 to take out: what was counted less what was expected as the
    /// line was added, so issuing can go on during the count, less what the sheet has <paramref name="posted"/> there before
    /// (docs/adr/0065). A place not counted, or on no line any more, gets back what was posted.
    /// </summary>
    public static decimal ToPost(decimal? counted, decimal? expected, decimal posted) => (counted is { } c ? c - (expected ?? 0m) : 0m) - posted;

    /// <summary>
    /// The movements that bring stock up to what a sheet's lines say, over what it has <paramref name="posted"/> before; none where
    /// that's what it says already.
    /// </summary>
    /// <param name="lines">The sheet's lines, or none as it's cancelled: what it posted is all put back.</param>
    public static IReadOnlyList<StockPosting> Postings(CountSheet sheet, IReadOnlyList<CountSheetLine> lines, IReadOnlyList<CountPosted> posted)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(posted);
        var before = posted.ToDictionary(p => PlaceKey(p.ItemId, p.LocationId, p.Sublocation));
        List<StockPosting> postings = [];
        foreach (var line in lines)
        {
            before.Remove(PlaceKey(line.ItemId, line.LocationId, line.Sublocation), out var was);
            Add(line.ItemId, new StockPlace(line.LocationId, line.Sublocation), ToPost(line.Counted, line.Snapshot, was?.Quantity ?? 0m), was is not null);
        }

        foreach (var gone in before.Values)
        {
            Add(gone.ItemId, new StockPlace(gone.LocationId, gone.Sublocation), -gone.Quantity, isCorrection: true);
        }

        return postings;

        void Add(int itemId, StockPlace place, decimal change, bool isCorrection)
        {
            if (change != 0m)
            {
                postings.Add(new StockPosting(
                    StockMovementType.Count, itemId, Math.Abs(change), change < 0m ? place : null, change > 0m ? place : null,
                    FormNumbers.CountSheets, sheet.Id, sheet.Number, Remarks: isCorrection ? CountCorrectedText : null));
            }
        }
    }

    private const string CountCorrectedText = "Corrected on its count sheet";

    private static (int ItemId, int LocationId, string Sublocation) PlaceKey(int itemId, int locationId, string sublocation) =>
        (itemId, locationId, sublocation.ToUpperInvariant());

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
        return line.ItemId <= 0 || line.FromLocationId <= 0 ? $"{at}: select the item and the place it is at."
            : line.ToLocationId <= 0 ? $"{at}: select where it goes."
            : line.ToLocationId == line.FromLocationId && string.Equals(line.ToSublocation, line.FromSublocation, StringComparison.OrdinalIgnoreCase)
                ? $"{at}: it goes to the place it is already at. Select another location or shelf."
            : line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity ? $"{at}: type how much moves, above 0."
            : null;
    }
}
