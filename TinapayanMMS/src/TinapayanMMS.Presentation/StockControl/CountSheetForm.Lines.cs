using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>What the lines are made from: the items and places they pick, what's there as each is added, and the units they're counted in.</summary>
public sealed partial class CountSheetForm
{
    // The places of the lines taken off, and those the sheet has posted to, each at 0.
    private readonly List<StockAtPlace> _takenOff = [];

    /// <summary>The items a line picks: those with a place that's on no other line, and its own.</summary>
    public IEnumerable<ReceivingItemChoice> ItemsFor(CountSheetLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var taken = TakenBut(row);
        var free = Places.Where(p => !taken.Contains(KeyOf(p))).Select(p => p.ItemId).ToHashSet();
        foreach (var item in Choices.Items.Where(i => i.Id == row.Item?.Id || free.Contains(i.Id)))
        {
            yield return item;
        }
    }

    /// <summary>The line's item's places that are on no other line, its own first where nothing is left there.</summary>
    public IEnumerable<StockAtPlace> PlacesFor(CountSheetLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var taken = TakenBut(row);
        if (row.Place is { } own && !Places.Contains(own))
        {
            yield return own;
        }

        foreach (var place in Places.Where(p => p.ItemId == row.Item?.Id && !taken.Contains(KeyOf(p))))
        {
            yield return place;
        }
    }

    // The places with stock, and those of the lines taken off, which can be added again with nothing left there.
    private IEnumerable<StockAtPlace> Places => Choices.Places.Concat(_takenOff.Where(p => Choices.Places.All(at => KeyOf(at) != KeyOf(p))));

    /// <summary>Picks a line's item, and its place where there's one to pick: the only one at <see cref="Location"/>, else the only one it has.</summary>
    public Task PickItemAsync(CountSheetLineRow row, ReceivingItemChoice? item)
    {
        ArgumentNullException.ThrowIfNull(row);
        row.Item = item;
        if (row.Place is null)
        {
            var places = PlacesFor(row).ToList();
            var here = places.Where(p => p.LocationId == Location?.Id).ToList();
            return PickPlaceAsync(row, here.Count == 1 ? here[0] : places.Count == 1 ? places[0] : null);
        }

        return Task.CompletedTask;
    }

    /// <summary>Picks a line's place, and reads what's there now as what's expected: what this PC last read can be behind another's.</summary>
    public Task PickPlaceAsync(CountSheetLineRow row, StockAtPlace? place)
    {
        ArgumentNullException.ThrowIfNull(row);
        row.Place = place;
        row.Expect(place is null ? null : ExpectedAt(place));
        return place is null ? Task.CompletedTask : RunSafelyAsync(async () =>
        {
            try
            {
                await _view.ReadStockAsync();
                if (row.Place is { } read && KeyOf(read) == KeyOf(place))
                {
                    row.Expect(ExpectedAt(PlaceOf(place.ItemId, place.LocationId, place.Sublocation)!));
                }
            }
            catch
            {
                row.Place = null;
                throw;
            }
        });
    }

    // What a line added now expects at a place: what's on hand, but for what this sheet put there or took out before it was
    // reopened (docs/adr/0065). With that in it, the line would find nothing missing, and Complete put back what was.
    private decimal ExpectedAt(StockAtPlace place) => place.Quantity - PostedAt(place);

    private decimal PostedAt(StockAtPlace place) =>
        Posted.FirstOrDefault(p => (p.ItemId, p.LocationId, p.Sublocation.ToUpperInvariant()) == KeyOf(place))?.Quantity ?? 0m;

    private IReadOnlyList<CountPosted> Posted => _saved?.Posted ?? [];

    /// <summary>
    /// What takes an item below 0 at its place, where the business allows it: the warning that goes before the question
    /// (StockRules.BelowZeroWarning), empty where nothing does or the business doesn't allow it, as the server then refuses it anyway
    /// (docs/adr/0022). A count takes out the difference from what was expected as the line was added, so it goes below 0 only
    /// where stock left the place since: the sheet's figures are stale, and the warning says so by naming what's on hand now.
    /// </summary>
    /// <param name="lines">The lines to be posted, or none as the sheet is cancelled: what it posted is put back.</param>
    private string BelowZeroWarning(IReadOnlyCollection<CountSheetLineRow> lines)
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var counted = lines.Where(l => l.Place is not null).Select(l => (Place: l.Place!, Change: StockControlRules.ToPost(l.Counted, l.Snapshot, PostedAt(l.Place!)))).ToList();
        var onLines = counted.Select(c => KeyOf(c.Place)).ToHashSet();
        var putBack = Posted.Select(p => PlaceOf(p.ItemId, p.LocationId, p.Sublocation)!).Where(p => !onLines.Contains(KeyOf(p))).Select(p => (Place: p, Change: -PostedAt(p)));
        return StockRules.BelowZeroWarning(
        [
            .. counted.Concat(putBack).Where(c => c.Change < 0m && c.Place.Quantity + c.Change < 0m).Select(c => StockRules.BelowZeroLine(
                ItemOf(c.Place.ItemId)?.Name ?? "?", c.Place.Place, c.Place.Quantity, -c.Change, NameOf(ItemOf(c.Place.ItemId)?.StandardUnitId))),
        ]);
    }

    private HashSet<(int ItemId, int LocationId, string Sublocation)> TakenBut(CountSheetLineRow? row) =>
        [.. Lines.Where(l => l != row).Select(l => l.Place).OfType<StockAtPlace>().Select(KeyOf)];

    private static (int ItemId, int LocationId, string Sublocation) KeyOf(StockAtPlace place) =>
        (place.ItemId, place.LocationId, place.Sublocation.ToUpperInvariant());

    /// <summary>The standard unit of a line's item, as its stock is kept in.</summary>
    public string UnitOf(CountSheetLineRow line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return NameOf(line.Item?.StandardUnitId);
    }

    /// <summary>The unit a line's Counted is in: its item's counting unit as the line was added, else the standard one.</summary>
    public string CountingUnitOf(CountSheetLineRow line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.UnitId is { } unit ? NameOf(unit) : UnitOf(line);
    }

    /// <summary>The same with what one is: "sack (= 25 kg)".</summary>
    public string CountingUnitTextOf(CountSheetLineRow line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line is { UnitId: { } unit, UomFactor: { } factor } ? UnitConversionRules.Describe(NameOf(unit), factor, UnitOf(line)) : UnitOf(line);
    }

    /// <summary>Whether a line is counted in a unit other than the standard one, so it has a Loose (docs/adr/0060).</summary>
    public static bool HasLoose(CountSheetLineRow line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.UnitId is not null;
    }

    /// <summary>Whether any line is: the sheet then shows Loose, and what each line comes to.</summary>
    public bool HasLooseLines => Lines.Any(HasLoose);

    private string NameOf(int? unitId) => Choices.Units.FirstOrDefault(u => u.Id == unitId)?.Abbreviation ?? string.Empty;

    private void RemoveLine()
    {
        if (SelectedLine is { } line && Lines.Remove(line) && line.Place is { } place)
        {
            KeepPlace(place);
        }
    }

    private void KeepPlace(StockAtPlace place)
    {
        if (_takenOff.All(p => KeyOf(p) != KeyOf(place)))
        {
            _takenOff.Add(place with { Quantity = 0m });
        }
    }

    // What's there is read first, as it's what each line expects from then on.
    private async Task AddByLocationAsync()
    {
        await _view.ReadStockAsync();
        AsUndoStep(AddByLocation);
    }

    // Adds a line for each item with stock at Location, by its name, but those already on the sheet.
    private void AddByLocation()
    {
        var taken = TakenBut(null);
        foreach (var blank in Lines.Where(l => l.IsBlank).ToList())
        {
            Lines.Remove(blank);
        }

        var items = Choices.Items.ToDictionary(i => i.Id);
        foreach (var place in Choices.Places.Where(p => p.HoldsStock && p.LocationId == Location?.Id && !taken.Contains(KeyOf(p)))
            .OrderBy(p => items.GetValueOrDefault(p.ItemId)?.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Sublocation, StringComparer.CurrentCultureIgnoreCase))
        {
            var line = new CountSheetLineRow { Item = items.GetValueOrDefault(place.ItemId), Place = place };
            line.Expect(ExpectedAt(place));
            Lines.Add(Watched(line));
        }
    }
}
