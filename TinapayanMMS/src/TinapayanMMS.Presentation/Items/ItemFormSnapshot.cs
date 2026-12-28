using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Presentation.Items;

/// <summary>
/// An item's form as one undo step holds it (ItemForm): which item it is, and every field and Storage row as typed, the
/// picks by id. Two are the same when every field is and the rows are, in order.
/// </summary>
/// <param name="StandardUnitConversion">How many of the standard unit picked one of the saved one is, as asked (ItemForm.PickStandardUnitAsync); null for none.</param>
public sealed record ItemFormSnapshot(
    int EditingId, string Name, string Description, int? CategoryId,
    int? StandardUnitId, int? PurchasingUnitId, decimal? PurchasingFactor, int? IssuingUnitId, decimal? IssuingFactor,
    decimal? ReorderPoint, decimal? ReorderQuantity, int? PreferredSupplierId, int? DefaultLocationId, string DefaultSublocation,
    string Remarks, bool IsActive, ItemMeasurements Measurements,
    decimal? StandardUnitConversion = null, InventoryType InventoryType = InventoryType.Stocked, IReadOnlyList<StorageRowSnapshot>? Storage = null,
    CountedIn CountsIn = CountedIn.StandardUnit)
    : IFormSnapshot<ItemFormSnapshot>
{
    // The fields compared with the rows set aside, which a record compares by reference, then the rows.
    public bool ShowsSameAs(ItemFormSnapshot other) =>
        this with { Storage = null } == other with { Storage = null }
        && (Storage ?? []).SequenceEqual(other.Storage ?? []);
}
