using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.UseCases.StockControl;

/// <summary>
/// An item's Storage table, saved with the item (docs/adr/0048): each place's change posted as one adjustment, numbered
/// ADJ-YYYY-####, inFlow's way: a line a place, by the difference from what the table showed (docs/adr/0049). It runs inside
/// the item's save, so both stand or neither does, and asks Stock Control's Edit right as any adjustment does.
/// </summary>
internal sealed class ItemStoragePosting(StockAdjustmentEditor adjustments, ILocationRepository locations, TimeProvider clock)
{
    public const string Remarks = "Changed on the item's Storage table.";

    public const string NoLocationText = "Select the location of each Storage row, or clear the row.";

    public static string TwiceText(string place) => $"{place} is on two rows of Storage. Type each place's quantity on one row.";

    public const string BelowZeroText = "A Storage quantity can't be below 0. Type how much is there, or remove the row.";

    public static string NotStockedText(string name) =>
        $"{name} is non-stocked, so no stock of it is kept at any place. Make it stocked to change its Storage, or undo the changes typed there.";

    /// <summary>
    /// Posts what <paramref name="changes"/> change of <paramref name="item"/>'s stock; the adjustment's id, or null when
    /// nothing changed. The caller publishes it, once its transaction is committed.
    /// </summary>
    public async Task<int?> PostAsync(Item item, IReadOnlyList<StorageChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Any(c => c.LocationId <= 0))
        {
            throw new BusinessRuleException(NoLocationText);
        }

        if (changes.Any(c => c.Quantity < 0m))
        {
            throw new BusinessRuleException(BelowZeroText);
        }

        var names = (await locations.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id, l => l.Name);
        var places = changes
            .Select(c => (c.LocationId, Sublocation: (c.Sublocation ?? string.Empty).Trim(), Change: Rounded(c.Quantity) - Rounded(c.OnHand)))
            .ToList();
        if (places.GroupBy(p => (p.LocationId, p.Sublocation.ToUpperInvariant())).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new BusinessRuleException(TwiceText(PlaceText(names, twice.First().LocationId, twice.First().Sublocation)));
        }

        places.RemoveAll(p => p.Change == 0m);
        if (places.Count == 0)
        {
            return null;
        }

        if (item.InventoryType == InventoryType.NonStocked)
        {
            throw new BusinessRuleException(NotStockedText(item.Name));
        }

        if (places.Exists(p => !names.ContainsKey(p.LocationId)))
        {
            throw new BusinessRuleException("A Storage row's location isn't there any more. Select it again.");
        }

        if (places.Find(p => p.Sublocation.Length > Domain.Entities.Sublocation.NameMaxLength) is { LocationId: > 0 } tooLong)
        {
            throw new BusinessRuleException($"{tooLong.Sublocation} is too long for a sublocation: at most {Domain.Entities.Sublocation.NameMaxLength} characters.");
        }

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        List<StockAdjustmentLineDetail> lines =
            [.. places.Select(p => new StockAdjustmentLineDetail(item.Id, p.LocationId, p.Sublocation, 0m, p.Change, null))];
        return await adjustments.PostAsync(
            new StockAdjustmentSaveRequest(
                new StockAdjustmentDetail(0, AdjustmentKind.Adjustment, null, AdjustmentStatus.Draft, today, Remarks, null, 0, null, null, null, null, lines), null),
            number: null,
            publishes: false,
            cancellationToken);
    }

    private static decimal Rounded(decimal quantity) => Math.Round(quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);

    private static string PlaceText(Dictionary<int, string> names, int locationId, string sublocation)
    {
        var name = names.GetValueOrDefault(locationId, "that location");
        return sublocation.Length == 0 ? name : $"{name}/{sublocation}";
    }
}
