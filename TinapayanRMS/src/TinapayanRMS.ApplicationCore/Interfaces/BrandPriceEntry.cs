using TinapayanRMS.ApplicationCore.Mms;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// One brand price as a Save sends it (IRawMaterialRepository.SaveAsync): its brand, the pack it's purchased in, what the
/// pack holds as typed, and its price. The repository works out the base units the pack holds from the contents
/// (RawMaterialRules.BaseUnitsPerPack), so a pack of the base unit holds 1, and a standard contents unit converts as
/// StandardUnitRules has it.
/// </summary>
/// <param name="PackUnitOfMeasureId">The pack's unit of measure, or null for a price per base unit.</param>
/// <param name="ContentsQuantity">How many of the contents unit one pack holds: the 20 of "20 kg".</param>
/// <param name="ContentsUnitOfMeasureId">The contents' unit of measure, or null for the base unit.</param>
/// <param name="Mms">The item of TinapayanMMS's it's matched to, or null for none.</param>
public sealed record BrandPriceEntry(
    string? Brand,
    int? PackUnitOfMeasureId,
    decimal ContentsQuantity,
    int? ContentsUnitOfMeasureId,
    decimal Price,
    MmsMatch? Mms = null)
{
    /// <summary>A price per base unit: a pack of one base unit.</summary>
    public static BrandPriceEntry PerBaseUnit(string? brand, decimal price) =>
        new(brand, null, 1m, null, price);
}
