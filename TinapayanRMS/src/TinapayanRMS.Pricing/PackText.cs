using System.Globalization;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Pricing;

/// <summary>
/// The pack a brand price or price history entry is for, as text: "case of 20 kg", "box of 500 pc", just "kilogram" for a
/// pack that is a standard unit holding just one of itself (however its contents were typed), and the base unit's name for a price per base unit. Its units of measure must be
/// loaded (RawMaterialBrandPrice.PackUnit and ContentsUnit, as the repositories read them).
/// </summary>
public static class PackText
{
    public static string Of(RawMaterialBrandPrice price, RawMaterial? material) =>
        Of(price.PackUnit, price.BaseUnitsPerPack, price.ContentsQuantity, price.ContentsUnit, material);

    public static string Of(RawMaterialPriceHistory entry, RawMaterial? material) =>
        Of(entry.PackUnit, entry.BaseUnitsPerPack, entry.ContentsQuantity, entry.ContentsUnit, material);

    /// <param name="contentsUnit">The contents' unit, or null for the base unit.</param>
    public static string Of(
        UnitOfMeasure? pack, decimal baseUnitsPerPack, decimal contentsQuantity, UnitOfMeasure? contentsUnit, RawMaterial? material)
    {
        if (pack is null)
        {
            return BaseUnitText.NameOf(material);
        }

        if ((contentsUnit?.Id == pack.Id && contentsQuantity == 1m)
            || (material is not null
                && StandardUnitRules.BaseUnitsPerUnit(pack, material.Type, material.BaseUnit) == baseUnitsPerPack))
        {
            return pack.Name;
        }

        var unit = contentsUnit?.Abbreviation ?? BaseUnitText.AbbreviationOf(material);
        return string.Create(CultureInfo.CurrentCulture, $"{pack.Name} of {contentsQuantity:#,0.####} {unit}");
    }
}
