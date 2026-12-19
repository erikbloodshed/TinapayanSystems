namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A material the warehouse keeps (the Items screen, docs/adr/0020, docs/adr/0021): flour, butter, boxes. Its stock is kept
/// in its standard unit; it may be bought in a purchasing unit and issued in an issuing unit, each with how many standard
/// units one is. An item is made inactive, never deleted.
/// </summary>
public sealed class Item
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 300;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int? CategoryId { get; set; }

    /// <summary>
    /// Whether its stock is kept (docs/adr/0047): a non-stocked item comes in on purchase orders and goes out on releases
    /// with no lot, no place and no movement. It changes at any time; a form's line saved before keeps what it was.
    /// </summary>
    public Enums.InventoryType InventoryType { get; set; } = Enums.InventoryType.Stocked;

    /// <summary>The unit its stock is kept in; not changed once it has a movement (Phase 6).</summary>
    public int StandardUnitId { get; set; }

    /// <summary>What it's bought in; null for the standard unit.</summary>
    public int? PurchasingUnitId { get; set; }

    /// <summary>Standard units in one purchasing unit: 25 for a 25 kg sack. Null with no purchasing unit.</summary>
    public decimal? PurchasingFactor { get; set; }

    /// <summary>What it's issued in; null for the standard unit.</summary>
    public int? IssuingUnitId { get; set; }

    /// <summary>Standard units in one issuing unit. Null with no issuing unit.</summary>
    public decimal? IssuingFactor { get; set; }

    /// <summary>At or below this, in standard units, it's due for reordering; null: never.</summary>
    public decimal? ReorderPoint { get; set; }

    /// <summary>How much to order, in standard units; Reorder Stock rounds it up to purchasing units.</summary>
    public decimal? ReorderQuantity { get; set; }

    public int? PreferredSupplierId { get; set; }

    /// <summary>Who it last came from: set by receiving (Phase 6).</summary>
    public int? LastSupplierId { get; set; }

    /// <summary>Where it's put away, as a rule: a receipt's line starts there.</summary>
    public int? DefaultLocationId { get; set; }

    /// <summary>The shelf or bin within the default location; empty for none.</summary>
    public string DefaultSublocation { get; set; } = string.Empty;

    /// <summary>Its lots carry an expiry date (docs/adr/0023).</summary>
    public bool TracksExpiry { get; set; }

    /// <summary>Days from receipt to expiry, as a rule: a receipt's lot suggests its expiry from it.</summary>
    public int? ShelfLifeDays { get; set; }

    /// <summary>What one of its standard unit weighs and measures, as far as it was typed.</summary>
    public ItemMeasurements Measurements { get; set; } = ItemMeasurements.None;

    public string? Remarks { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// TinapayanRMS's raw material id, unique when set, which TinapayanBMS's requisitions name their materials by (docs/adr/0038).
    /// Nothing sets it since the import went (docs/adr/0039): it waits for that app's next plan.
    /// </summary>
    public int? RmsMaterialId { get; set; }

    /// <summary>When it was last saved, local time (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>The suppliers who sell it, each with their own code, pack and last price.</summary>
    public List<SupplierItem> Suppliers { get; set; } = [];
}

/// <summary>A supplier's catalog entry for an item: unique per supplier and item.</summary>
public sealed class SupplierItem
{
    public const int SupplierCodeMaxLength = 50;

    public int Id { get; set; }

    public int ItemId { get; set; }

    public int SupplierId { get; set; }

    /// <summary>What the supplier calls it.</summary>
    public string? SupplierCode { get; set; }

    /// <summary>The supplier's own pack; null for the item's purchasing unit.</summary>
    public int? PackUnitId { get; set; }

    /// <summary>Standard units in one pack; null with no pack of its own.</summary>
    public decimal? PackFactor { get; set; }

    /// <summary>The last price per pack, from the last purchase order (Phase 7).</summary>
    public decimal? LastPrice { get; set; }

    /// <summary>The day <see cref="LastPrice"/> was set, by an order placed or by hand; null with none, or from before it was kept.</summary>
    public DateOnly? PricedOn { get; set; }

    public int? LeadTimeDays { get; set; }
}

/// <summary>
/// A change of an item's standard unit, its records converted with it (docs/adr/0044): who made it and when, so what was
/// told in the old unit before it, TinapayanBMS's count of a release, is known as such.
/// </summary>
public sealed class ItemUnitChange
{
    public int Id { get; set; }

    public int ItemId { get; set; }

    public int FromUnitId { get; set; }

    public int ToUnitId { get; set; }

    /// <summary>How many of the new unit one of the old is.</summary>
    public decimal PerOld { get; set; }

    public DateTime ChangedAt { get; set; }

    public int ChangedByUserId { get; set; }
}
