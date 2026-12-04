namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// Old: an alternative unit a raw material was bought or used in, defined in the material's base unit
/// (1 bag = 25,000 g, 1 roll = 1,000 cm), retired on 2026-12-04 for each price's own pack and each packaging line's
/// unit of measure. Nothing writes one any more; the rows stay, for BrandPricePacksUpgrade and
/// PackagingLineUnitsUpgrade to read on a database they haven't reached yet, until the table is dropped with the other
/// legacy columns (the build plan's open items).
/// </summary>
public sealed class RawMaterialUnit
{
    public int Id { get; set; }

    public int RawMaterialId { get; set; }

    public RawMaterial? RawMaterial { get; set; }

    public int UnitOfMeasureId { get; set; }

    public UnitOfMeasure? UnitOfMeasure { get; set; }

    /// <summary>Base units in one of this unit (grams, for an ingredient), always positive.</summary>
    public decimal BaseUnitsPerUnit { get; set; }

    /// <summary>Optional note shown beside the unit, e.g. "Standard flour bag (25 kg)".</summary>
    public string? Description { get; set; }
}
