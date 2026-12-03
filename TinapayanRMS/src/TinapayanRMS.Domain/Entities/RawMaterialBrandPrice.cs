namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// What one supplier's or brand's pack of a Purchased raw material costs now: a row of the Purchase Cost Setup. A material
/// can be bought from several suppliers and brands, each in a pack of its own (a 20 kg case from one, a 25 kg case from
/// another), and is costed at the dearest of them per base unit (TinapayanRMS.ApplicationCore.RawMaterialRules.ApplyBrandPrices).
/// Price history only logs the price that set the cost.
/// </summary>
public sealed class RawMaterialBrandPrice
{
    public int Id { get; set; }

    public int RawMaterialId { get; set; }

    public RawMaterial? RawMaterial { get; set; }

    /// <summary>Optional: who it's bought from (Settings → Suppliers), when that's worth telling apart from the brand.</summary>
    public int? SupplierId { get; set; }

    /// <summary>Optional: a material bought in one brand needn't name it.</summary>
    public string? Brand { get; set; }

    /// <summary>The unit Price is for, the pack it's bought in (a case, a bag, a box), or null for a price per base unit.</summary>
    public int? PackUnitId { get; set; }

    public UnitOfMeasure? PackUnit { get; set; }

    /// <summary>
    /// How many base units one pack holds (20,000 for a 20 kg case of an ingredient, 500 for a box of 500 pieces): this
    /// row's own, whatever another row's pack of the same unit holds. 1 for a price per base unit. Always positive. What the
    /// cost is worked out from; <see cref="ContentsQuantity"/> and <see cref="ContentsUnitId"/> are only how it was typed.
    /// </summary>
    public decimal BaseUnitsPerPack { get; set; } = 1m;

    /// <summary>The pack's contents as typed, in <see cref="ContentsUnitId"/>: the 20 of "20 kg".</summary>
    public decimal ContentsQuantity { get; set; } = 1m;

    /// <summary>
    /// The unit the contents were typed in: the base unit (null), or a standard unit of the same kind (a kilogram of an
    /// ingredient, a metre of ribbon counted in millimetres; TinapayanRMS.ApplicationCore.StandardUnitRules).
    /// </summary>
    public int? ContentsUnitId { get; set; }

    public UnitOfMeasure? ContentsUnit { get; set; }

    /// <summary>Per pack (the price of one case, one roll, …), always positive.</summary>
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
