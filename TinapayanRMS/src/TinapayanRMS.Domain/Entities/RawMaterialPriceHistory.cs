namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// Only for Purchased raw materials — a Made ingredient's cost comes from its BOM instead. A log of
/// the prices the material has been costed at: saving brand prices (RawMaterialBrandPrice) that move
/// its cost adds the costed price, with its supplier, brand and pack, dated that day. Deleting an entry doesn't reprice anything.
/// </summary>
public sealed class RawMaterialPriceHistory
{
    public int Id { get; set; }

    public int RawMaterialId { get; set; }

    public RawMaterial? RawMaterial { get; set; }

    /// <summary>The day the material started being costed at this price.</summary>
    public DateOnly Date { get; set; }

    /// <summary>The pack Price is for, or null for a price per base unit.</summary>
    public int? PackUnitId { get; set; }

    public UnitOfMeasure? PackUnit { get; set; }

    /// <summary>How many base units the pack held, as it was then: an entry keeps its own size whatever came after.</summary>
    public decimal BaseUnitsPerPack { get; set; } = 1m;

    /// <summary>The pack's contents as they were typed, in <see cref="ContentsUnitId"/>.</summary>
    public decimal ContentsQuantity { get; set; } = 1m;

    /// <summary>The unit the contents were typed in: the base unit (null), or a standard unit of the same kind.</summary>
    public int? ContentsUnitId { get; set; }

    public UnitOfMeasure? ContentsUnit { get; set; }

    /// <summary>Who it was bought from (Settings → Suppliers), if that was named.</summary>
    public int? SupplierId { get; set; }

    /// <summary>The brand whose price this was, if it was named.</summary>
    public string? Brand { get; set; }

    /// <summary>Per pack (the price of one sack, one roll, …), as it appears on the receipt.</summary>
    public decimal Price { get; set; }

    /// <summary>
    /// Old: the alternative unit the price was for, before each price had a pack of its own (2026-12-03). Read only by
    /// BrandPricePacksUpgrade, which moves it into the pack and clears it; dropped once every database has had it.
    /// </summary>
    public int? UnitId { get; set; }

    /// <summary>
    /// Old: the supplier as it was typed, before suppliers were a list (2026-12-03, column supplier). Read only by
    /// SuppliersUpgrade, which turns it into <see cref="SupplierId"/> and clears it; dropped once every database has had it.
    /// </summary>
    public string? LegacySupplier { get; set; }
}
