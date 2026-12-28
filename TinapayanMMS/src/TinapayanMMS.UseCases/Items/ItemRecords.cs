using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Items;

/// <summary>
/// An item as the Items screen's table lists it: its name, the category it's filed in, what it has in stock in its
/// standard unit, whether its stock is kept (docs/adr/0047), and when it was last saved (SavedVersionRules).
/// </summary>
/// <param name="CategoryName">The category's name; null for an item filed in none.</param>
/// <param name="UnitAbbreviation">The standard unit's abbreviation ("kg"), which the stock is counted in.</param>
/// <param name="OnHand">Its stock now, in standard units, every place together.</param>
public sealed record ItemSummary(
    int Id,
    string Name,
    int? CategoryId,
    string? CategoryName,
    string UnitAbbreviation,
    decimal OnHand,
    bool IsActive,
    int? RmsMaterialId,
    DateTime? UpdatedAt,
    InventoryType InventoryType = InventoryType.Stocked);

/// <summary>An item filed in another category (none: no category), as the list's drag or Move To files it.</summary>
public sealed record ItemMove(int ItemId, int? CategoryId);

/// <summary>The list's Rename: the item's new name, and the saved-version checks of the forms holding it with changes.</summary>
public sealed record ItemRename(int ItemId, string Name, IReadOnlyList<ApplicationCore.Rules.SavedVersionCheck> Checks);

/// <summary>The list's moves, saved together, with the saved-version checks of the forms holding them with changes.</summary>
public sealed record ItemMoves(IReadOnlyList<ItemMove> Moves, IReadOnlyList<ApplicationCore.Rules.SavedVersionCheck> Checks);

/// <summary>
/// A supplier an item came from (docs/adr/0053): what one of its purchasing unit (its standard unit with none) last cost, any
/// VAT in it.
/// </summary>
public sealed record CatalogEntry(int SupplierId, decimal? LastPrice);

/// <summary>An item as the Items screen edits it (docs/adr/0021): its units, reorder figures, default place and catalog.</summary>
/// <param name="Suppliers">As the deliveries keep it: read here, and left as it is by the item's save.</param>
/// <param name="Measurements">Its weight and dimensions; null from a window from before they were kept, which leaves them as they are.</param>
/// <param name="InventoryType">
/// Whether its stock is kept (docs/adr/0047); null from a window from before it was kept, which leaves it as it is (a new
/// item stocked).
/// </param>
/// <param name="CountsIn">Which of its units it's counted in (docs/adr/0060); null leaves it as it is (a new item's standard unit).</param>
public sealed record ItemDetail(
    int Id, string Name, string? Description, int? CategoryId,
    int StandardUnitId, int? PurchasingUnitId, decimal? PurchasingFactor, int? IssuingUnitId, decimal? IssuingFactor,
    decimal? ReorderPoint, decimal? ReorderQuantity, int? PreferredSupplierId, int? LastSupplierId,
    int? DefaultLocationId, string DefaultSublocation, string? Remarks, bool IsActive,
    int? RmsMaterialId, DateTime? UpdatedAt, IReadOnlyList<CatalogEntry> Suppliers, ItemMeasurements? Measurements = null,
    InventoryType? InventoryType = null, CountedIn? CountsIn = null);

/// <summary>An item's Save: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'.</summary>
/// <param name="StandardUnitConversion">
/// The change of the item's standard unit, as the form asked it (docs/adr/0044): its records are converted by it. Null
/// for none: a saved item with records then keeps its standard unit.
/// </param>
/// <param name="Storage">The places whose quantity the item's Storage table changed (docs/adr/0048), posted with the save as an adjustment; none for no change.</param>
public sealed record ItemSaveRequest(
    ItemDetail Item, DateTime? OpenedSavedAt, UnitConversionAnswer? StandardUnitConversion = null, IReadOnlyList<StorageChange>? Storage = null);

/// <summary>
/// A place's quantity changed on an item's Storage table (docs/adr/0048): what the table showed on hand there, and what was
/// typed, in the item's standard unit. The difference is posted, so what moved there since the table was read isn't undone.
/// </summary>
public sealed record StorageChange(int LocationId, string Sublocation, decimal OnHand, decimal Quantity);

/// <summary>
/// How many of an item's new standard unit one of <paramref name="FromUnitId"/> is: refused unless that's still the
/// unit it's kept in, so an answer to another PC's figures never converts them again.
/// </summary>
public sealed record UnitConversionAnswer(int FromUnitId, decimal PerOld);

/// <summary>One of what an item's form picks from.</summary>
public sealed record Choice(int Id, string Name, bool IsActive);

/// <summary>
/// What an item's form picks from: categories, units, locations with their sublocations, suppliers; and whether its Storage
/// table has a Sublocation column, as Settings → Stock and Purchasing says.
/// </summary>
public sealed record ItemChoices(
    IReadOnlyList<Choice> Categories, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<LocationDetail> Locations, IReadOnlyList<Choice> Suppliers,
    ReceivingFields Fields);

/// <summary>
/// An item a supplier sells, as the Suppliers screen's Supplier's Products tab shows it: the last price is of one
/// <paramref name="Unit"/> (the item's purchasing unit, else its standard unit), any
/// VAT in it (docs/adr/0053), set on <paramref name="PricedOn"/>.
/// </summary>
public sealed record SupplierCatalogLine(int ItemId, string ItemName, decimal? LastPrice, string Unit = "", DateOnly? PricedOn = null);
