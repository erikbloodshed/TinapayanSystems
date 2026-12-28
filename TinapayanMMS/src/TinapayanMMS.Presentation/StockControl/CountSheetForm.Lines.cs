using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>What the lines are made from: the items and places they pick, what's there as each is added, and the units they're counted in.</summary>
public sealed partial class CountSheetForm
{
    // The places of the lines taken off, each at 0.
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
        return place is null ? Task.CompletedTask : RunSafelyAsync(async () =>
        {
            try
            {
                await _view.ReadStockAsync();
                if (row.Place is { } read && KeyOf(read) == KeyOf(place))
                {
                    row.Expect(PlaceOf(place.ItemId, place.LocationId, place.Sublocation)!);
                }
            }
            catch
            {
                row.Place = null;
                throw;
            }
        });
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
        if (SelectedLine is { } line && Lines.Remove(line) && line.Place is { } place && _takenOff.All(p => KeyOf(p) != KeyOf(place)))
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
            Lines.Add(Watched(new CountSheetLineRow { Item = items.GetValueOrDefault(place.ItemId), Place = place }));
        }
    }
}
