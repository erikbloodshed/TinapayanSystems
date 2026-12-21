using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Items;

/// <summary>A place stock was read at: a location and its sublocation.</summary>
public sealed record StoragePlace(int LocationId, string Sublocation);

/// <summary>
/// A row of an item's Storage table as an undo step holds it: the place by id, the quantity typed, and the place it was
/// read at (none for one typed in).
/// </summary>
public sealed record StorageRowSnapshot(int? LocationId, string Sublocation, decimal? Quantity, StoragePlace? ReadAt = null);

/// <summary>
/// A row of an item's Storage table (docs/adr/0048): a place, a location and its sublocation, and how much of the item is
/// there in its standard unit, as stock had it when the table was read or as typed since. Save posts the difference.
/// </summary>
public sealed class StorageRow : ObservableRow
{
    private LocationDetail? _location;

    public LocationDetail? Location
    {
        get => _location;
        set => RaiseAndSetIfChanged(ref _location, value);
    }

    private string _sublocation = string.Empty;

    public string Sublocation
    {
        get => _sublocation;
        set => RaiseAndSetIfChanged(ref _sublocation, value ?? string.Empty);
    }

    private decimal? _quantity;

    public decimal? Quantity
    {
        get => _quantity;
        set => RaiseAndSetIfChanged(ref _quantity, value);
    }

    /// <summary>The place stock had it at when the table was read, whatever is picked or typed since; null for a row typed in.</summary>
    public StoragePlace? ReadAt { get; init; }

    /// <summary>Nothing picked or typed: a row left so is no place.</summary>
    public bool IsBlank => Location is null && Sublocation.Length == 0 && Quantity is null;

    public StorageRowSnapshot ToSnapshot() => new(Location?.Id, Sublocation, Quantity, ReadAt);
}
