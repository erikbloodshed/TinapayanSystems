using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>
/// A count sheet's line, typed straight into its table: the item and one of its places (docs/adr/0049), what was there as it was
/// added, which stands from then on (docs/adr/0064), and what was counted.
/// </summary>
public sealed class CountSheetLineRow : ObservableRow
{
    private ReceivingItemChoice? _item;

    /// <summary>The item: another one picked has its own places and units, so what the line said of the first goes.</summary>
    public ReceivingItemChoice? Item
    {
        get => _item;
        set
        {
            if (value?.Id != _item?.Id)
            {
                if (_item is not null)
                {
                    (Place, Typed, Loose) = (null, null, null);
                }

                (UnitId, UomFactor) = value is { CountingUnitId: { } unit, CountingFactor: { } factor } ? (unit, factor) : ((int?)null, (decimal?)null);
                TypedInUnitId = value?.StandardUnitId;
            }

            RaiseAndSetIfChanged(ref _item, value);
        }
    }

    private StockAtPlace? _place;

    /// <summary>Where it's counted: picking it takes what's there now as what's expected.</summary>
    public StockAtPlace? Place
    {
        get => _place;
        set
        {
            if (RaiseAndSetIfChanged(ref _place, value))
            {
                Expect(value?.Quantity);
            }
        }
    }

    /// <summary>On hand as the line was added, but for what the sheet itself posted; none before its place is picked.</summary>
    public decimal? Snapshot { get; private set; }

    /// <summary>The unit it's counted in, as the line was added (docs/adr/0060); null for the standard unit.</summary>
    public int? UnitId { get; private set; }

    /// <summary>Standard units in one of <see cref="UnitId"/>; null with none.</summary>
    public decimal? UomFactor { get; private set; }

    /// <summary>
    /// The item's standard unit as the line was added (docs/adr/0044): the save refuses it once the item is kept in another. None
    /// for a saved line, which the sheet's saved version guards.
    /// </summary>
    public int? TypedInUnitId { get; private set; }

    private decimal? _typed;

    /// <summary>What's typed in Counted: how many of the unit it's counted in.</summary>
    public decimal? Typed { get => _typed; set => Count(ref _typed, value); }

    private decimal? _loose;

    /// <summary>What was in opened packs, in the standard unit; for a line counted in another alone.</summary>
    public decimal? Loose { get => _loose; set => Count(ref _loose, value); }

    /// <summary>What was counted, in the standard unit; null with nothing typed.</summary>
    public decimal? Counted => UomFactor is { } factor ? StockControlRules.CountedOf(Typed, Loose, factor) : Typed;

    private void Count(ref decimal? field, decimal? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (RaiseAndSetIfChanged(ref field, value, name))
        {
            RaisePropertyChanged(nameof(Counted));
            RaisePropertyChanged(nameof(Difference));
        }
    }

    /// <summary>What was counted less the snapshot: what completing the count posts.</summary>
    public decimal? Difference => Counted is { } counted && Snapshot is { } snapshot ? counted - snapshot : null;

    public bool IsBlank => Item is null && Typed is null;

    /// <summary>The line as it was, its item and its place as the choices have them now.</summary>
    internal static CountSheetLineRow Of(CountSheetLineSnapshot line, ReceivingItemChoice? item, StockAtPlace? place) => new()
    {
        _item = item, _place = place, Snapshot = line.Snapshot, UnitId = line.UnitId, UomFactor = line.UomFactor, TypedInUnitId = line.TypedInUnitId,
        _typed = line.Typed, _loose = line.Loose,
    };

    /// <summary>Takes <paramref name="quantity"/> as what's expected at its place.</summary>
    internal void Expect(decimal? quantity)
    {
        Snapshot = quantity;
        RaisePropertyChanged(nameof(Snapshot));
        RaisePropertyChanged(nameof(Difference));
    }

    /// <summary>Its item and its place as they were just read; what was expected, and the unit it's counted in, stay.</summary>
    internal void Reread(ReceivingItemChoice? item, StockAtPlace? place)
    {
        RaiseAndSetIfChanged(ref _item, item, nameof(Item));
        RaiseAndSetIfChanged(ref _place, place, nameof(Place));
    }

    public CountSheetLineSnapshot ToSnapshot() =>
        new(Item?.Id, Place?.LocationId, Place?.Sublocation ?? string.Empty, Snapshot, Typed, UnitId, UomFactor, Loose, TypedInUnitId);
}

public sealed record CountSheetLineSnapshot(
    int? ItemId, int? LocationId, string Sublocation, decimal? Snapshot, decimal? Typed, int? UnitId, decimal? UomFactor, decimal? Loose, int? TypedInUnitId);
