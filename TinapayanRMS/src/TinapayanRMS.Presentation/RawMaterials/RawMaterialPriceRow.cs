using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A row in the Price History grid: the entry, who it was from (named as <paramref name="suppliers"/> names it now, so a
/// supplier renamed shows its new name), the pack it was priced in, and what that comes to per base unit.
/// </summary>
public sealed class RawMaterialPriceRow(RawMaterialPriceHistory entry, RawMaterial? material, RawMaterialSuppliers suppliers)
{
    public RawMaterialPriceHistory Entry { get; } = entry;

    public DateOnly Date => Entry.Date;

    /// <summary>The pack, as it was then: "case of 20 kg", or the base unit for a price per base unit.</summary>
    public string UnitName => PackText.Of(Entry, material);

    public string Supplier => suppliers.NameOf(Entry.SupplierId) ?? string.Empty;

    public string Brand => Entry.Brand ?? string.Empty;

    public decimal Price => Entry.Price;

    public decimal CostPerBaseUnit => UnitConversionRules.CostPerBaseUnit(Entry.Price, Entry.BaseUnitsPerPack);
}
