using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>A transfer's line, typed straight into its table: the item, one of its places with stock (docs/adr/0049), where it goes, how much.</summary>
public sealed class StockTransferLineRow : ObservableRow
{
    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item
    {
        get => _item;
        set
        {
            var was = _item?.Id;
            if (RaiseAndSetIfChanged(ref _item, value) && Place is { } place && place.ItemId != value?.Id)
            {
                Place = null;
            }

            if (was != value?.Id)
            {
                TypedInUnitId = value?.StandardUnitId;
            }
        }
    }

    /// <summary>
    /// Its item's standard unit as its quantity was typed (docs/adr/0044): the item read again in another, the save refuses
    /// the line until it's typed again.
    /// </summary>
    public int? TypedInUnitId { get; set; }

    private StockAtPlace? _place;

    /// <summary>Where it comes from: one of the item's places with stock.</summary>
    public StockAtPlace? Place { get => _place; set => RaiseAndSetIfChanged(ref _place, value); }

    private decimal? _quantity;

    public decimal? Quantity
    {
        get => _quantity;
        set
        {
            if (RaiseAndSetIfChanged(ref _quantity, value))
            {
                TypedInUnitId = Item?.StandardUnitId;
            }
        }
    }

    private LocationDetail? _to;

    public LocationDetail? To { get => _to; set => RaiseAndSetIfChanged(ref _to, value); }

    private string _toSublocation = string.Empty;

    public string ToSublocation { get => _toSublocation; set => RaiseAndSetIfChanged(ref _toSublocation, value ?? string.Empty); }

    /// <summary>Blank while nothing of its own is typed: where it goes can be the form's To, which every new line starts with.</summary>
    public bool IsBlank => Item is null && Place is null && Quantity is null;

    public StockTransferLineSnapshot ToSnapshot() =>
        new(Item?.Id, Place?.LocationId, Place?.Sublocation, To?.Id, ToSublocation, Quantity, TypedInUnitId);
}
