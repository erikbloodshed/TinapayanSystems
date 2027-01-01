
namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A material the warehouse keeps (the Items screen, docs/adr/0020, docs/adr/0021): flour, butter, boxes. Its stock is kept
/// in its standard unit; it may be purchased in a purchasing unit and issued in an issuing unit, each with how many standard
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
    /// Whether its stock is kept (docs/adr/0047): a non-stocked item comes in on purchase orders and goes out on material
    /// transfers with no place and no movement. It changes at any time; a form's line saved before keeps what it was.
    /// </summary>
    public Enums.InventoryType InventoryType { get; set; } = Enums.InventoryType.Stocked;

    /// <summary>The unit its stock is kept in; not changed once it has a movement (Phase 6).</summary>
    public int StandardUnitId { get; set; }

    /// <summary>What it's purchased in; null for the standard unit.</summary>
    public int? PurchasingUnitId { get; set; }

    /// <summary>Standard units in one purchasing unit: 25 for a 25 kg sack. Null with no purchasing unit.</summary>
    public decimal? PurchasingFactor { get; set; }

    /// <summary>What it's issued in; null for the standard unit.</summary>
    public int? IssuingUnitId { get; set; }

    /// <summary>Standard units in one issuing unit. Null with no issuing unit.</summary>
    public decimal? IssuingFactor { get; set; }

    /// <summary>Which of its units a count sheet counts it in (docs/adr/0060): one it hasn't got is its standard unit, once saved.</summary>
    public Enums.CountedIn CountsIn { get; set; } = Enums.CountedIn.StandardUnit;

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

    /// <summary>What one of its standard unit weighs and measures, as far as it was typed.</summary>
    public ItemMeasurements Measurements { get; set; } = ItemMeasurements.None;

    public string? Remarks { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// TinapayanRMS's raw material id, unique when set, which TinapayanBMS names its materials by (docs/adr/0038).
    /// Nothing sets it since the import went (docs/adr/0039): it waits for that app's next plan.
    /// </summary>
    public int? RmsMaterialId { get; set; }

    /// <summary>When it was last saved, local time (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>The suppliers it came from, each with their last price (docs/adr/0052).</summary>
    public List<SupplierItem> Suppliers { get; set; } = [];
}

/// <summary>A supplier's catalog entry for an item: unique per supplier and item.</summary>
public sealed class SupplierItem
{
    public int Id { get; set; }

    public int ItemId { get; set; }

    public int SupplierId { get; set; }

    /// <summary>What one last cost, any VAT in it (docs/adr/0053), as goods came in: of one of the item's purchasing unit, or of its standard unit where it has none (docs/adr/0052).</summary>
    public decimal? LastPrice { get; set; }

    /// <summary>The day <see cref="LastPrice"/> was set, the delivery's or an import's; null with none, or from before it was kept.</summary>
    public DateOnly? PricedOn { get; set; }

    /// <summary>The price an import last gave, of the same unit: what <see cref="LastPrice"/> is while no later delivery says otherwise.</summary>
    public decimal? ImportedPrice { get; set; }

    /// <summary>The day it was imported, or the delivery's whose price it only repeated; null when none was, or from before that was kept.</summary>
    public DateOnly? ImportedOn { get; set; }

    /// <summary>The day <see cref="ImportedPrice"/> was set, which importing it again leaves: <see cref="PricedOn"/> while it's the last price.</summary>
    public DateOnly? ImportedPricedOn { get; set; }

    /// <summary>
    /// The last received line there was as it was imported, 0 with none: a delivery of the same day with a later one came after it.
    /// Null when no import gave a price or cleared one: the supplier was only listed.
    /// </summary>
    public int? ImportedAfterLineId { get; set; }

    /// <summary>The received line whose price it only repeated: that delivery still says the price, put right or moved to another day.</summary>
    public int? ImportedRepeatsLineId { get; set; }
}

/// <summary>
/// A change of an item's standard unit, its records converted with it (docs/adr/0044): who made it and when, so what was
/// told in the old unit before it is known as such.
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
