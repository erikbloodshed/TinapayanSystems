using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.UseCases.StockControl;

/// <summary>
/// An item's Storage table, saved with the item (docs/adr/0048): each place's change posted as one adjustment, numbered
/// ADJ-YYYY-####, inFlow's way. A place lowered gives up its earliest-expiring lots first, as a release takes them; one
/// raised takes a new lot named after the adjustment, dated by the item's shelf life from today. It runs inside the item's
/// save, so both stand or neither does, and asks Stock Control's Edit right as any adjustment does.
/// </summary>
internal sealed class ItemStoragePosting(
    StockAdjustmentEditor adjustments, IStockReads reads, ILocationRepository locations, IFormNumberSource numbers, TimeProvider clock)
{
    public const string Remarks = "Changed on the item's Storage table.";

    public const string NoLocationText = "Pick the location of each Storage row, or clear the row.";

    public static string TwiceText(string place) => $"{place} is on two rows of Storage. Type each place's quantity on one row.";

    public static string NoShelfLifeText(string name) =>
        $"{name} expires and has no Shelf Life to date a new lot by. Set its Shelf Life, or bring it in on an order with its expiry.";

    public static string NothingThereText(string name, string place) => $"Nothing of {name} is at {place} to take.";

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
            throw new BusinessRuleException("A Storage row's location isn't there any more. Pick it again.");
        }

        if (places.Find(p => p.Sublocation.Length > Domain.Entities.Sublocation.NameMaxLength) is { LocationId: > 0 } tooLong)
        {
            throw new BusinessRuleException($"{tooLong.Sublocation} is too long for a sublocation: at most {Domain.Entities.Sublocation.NameMaxLength} characters.");
        }

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var number = await numbers.TakeNumberAsync(FormNumbers.Adjustments, today.Year, cancellationToken);
        var lots = await reads.LotsOfAsync(item.Id, cancellationToken);
        List<StockAdjustmentLineDetail> lines = [];
        foreach (var (locationId, sublocation, change) in places)
        {
            if (change > 0m)
            {
                lines.Add(new StockAdjustmentLineDetail(item.Id, null, number, NewLotExpiry(item, today), locationId, sublocation, 0m, change, null));
                continue;
            }

            lines.AddRange(TakenFrom(item, lots, names, locationId, sublocation, -change));
        }

        return await adjustments.PostAsync(
            new StockAdjustmentSaveRequest(
                new StockAdjustmentDetail(0, AdjustmentKind.Adjustment, null, AdjustmentStatus.Draft, today, Remarks, null, 0, null, null, null, null, lines), null),
            number,
            publishes: false,
            cancellationToken);
    }

    // What a place lowered by `quantity` gives up: its lots earliest expiry first (undated last), each what it has, the rest
    // from its earliest, which goes below 0 where the shop allows it and is refused where it doesn't (StockPoster).
    private static IEnumerable<StockAdjustmentLineDetail> TakenFrom(
        Item item, IReadOnlyList<LotAtPlace> lots, Dictionary<int, string> names, int locationId, string sublocation, decimal quantity)
    {
        var here = lots
            .Where(l => l.LocationId == locationId && string.Equals(l.Sublocation, sublocation, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.ExpiryDate ?? DateOnly.MaxValue).ThenBy(l => l.ReceivedOn).ThenBy(l => l.LotId)
            .ToList();
        if (here.Count == 0)
        {
            throw new BusinessRuleException(NothingThereText(item.Name, PlaceText(names, locationId, sublocation)));
        }

        Dictionary<int, decimal> taken = [];
        var left = quantity;
        foreach (var lot in here.Where(l => l.Quantity > 0m))
        {
            var take = Math.Min(lot.Quantity, left);
            taken[lot.LotId] = take;
            left -= take;
            if (left == 0m)
            {
                break;
            }
        }

        if (left > 0m)
        {
            taken[here[0].LotId] = taken.GetValueOrDefault(here[0].LotId) + left;
        }

        return here.Where(l => taken.ContainsKey(l.LotId))
            .Select(l => new StockAdjustmentLineDetail(item.Id, l.LotId, l.LotNumber, l.ExpiryDate, locationId, l.Sublocation, 0m, -taken[l.LotId], null));
    }

    private static DateOnly? NewLotExpiry(Item item, DateOnly today) =>
        !item.TracksExpiry ? null
        : item.ShelfLifeDays is { } days ? today.AddDays(days)
        : throw new BusinessRuleException(NoShelfLifeText(item.Name));

    private static decimal Rounded(decimal quantity) => Math.Round(quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);

    private static string PlaceText(Dictionary<int, string> names, int locationId, string sublocation)
    {
        var name = names.GetValueOrDefault(locationId, "that location");
        return sublocation.Length == 0 ? name : $"{name}/{sublocation}";
    }
}
