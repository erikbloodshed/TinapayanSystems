using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Presentation.Items;

/// <summary>A row of an item's Suppliers table as an undo step holds it.</summary>
public sealed record CatalogRowSnapshot(int? SupplierId, string SupplierCode, int? PackUnitId, decimal? PackFactor, decimal? LastPrice, decimal? LeadTimeDays);

/// <summary>
/// An item's form as one undo step holds it (ItemForm): which item it is, and every field and Suppliers row as typed, the
/// picks by id. Two are the same when every field is and the rows are, in order.
/// </summary>
/// <param name="StandardUnitConversion">How many of the standard unit picked one of the saved one is, as asked (ItemForm.PickStandardUnitAsync); null for none.</param>
public sealed record ItemFormSnapshot(
    int EditingId, string Name, string Description, int? CategoryId,
    int? StandardUnitId, int? PurchasingUnitId, decimal? PurchasingFactor, int? IssuingUnitId, decimal? IssuingFactor,
    decimal? ReorderPoint, decimal? ReorderQuantity, int? PreferredSupplierId, int? DefaultLocationId, string DefaultSublocation,
    bool TracksExpiry, decimal? ShelfLifeDays, string Remarks, bool IsActive, ItemMeasurements Measurements, IReadOnlyList<CatalogRowSnapshot> Suppliers,
    decimal? StandardUnitConversion = null, InventoryType InventoryType = InventoryType.Stocked, IReadOnlyList<StorageRowSnapshot>? Storage = null)
    : IFormSnapshot<ItemFormSnapshot>
{
    // The fields compared with the rows set aside (one list for both, which a record compares by reference), then the rows.
    private static readonly CatalogRowSnapshot[] NoRows = [];

    public bool ShowsSameAs(ItemFormSnapshot other) =>
        this with { Suppliers = NoRows, Storage = null } == other with { Suppliers = NoRows, Storage = null } && Suppliers.SequenceEqual(other.Suppliers)
        && (Storage ?? []).SequenceEqual(other.Storage ?? []);
}
