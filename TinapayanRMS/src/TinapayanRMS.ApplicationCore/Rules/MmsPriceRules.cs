using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// What a price of TinapayanMMS's comes to on a brand price here (docs/adr/0029): with VAT, as the shop pays it, for this
/// row's own pack, whatever pack the supplier's price is for.
/// </summary>
public static class MmsPriceRules
{
    /// <summary>
    /// The supplier's price for a pack of <paramref name="baseUnitsPerPack"/> base units: ₱1,180 a 25 kg bag before 12% VAT is
    /// ₱1,321.60 for a bag of 25,000 g, or ₱52.86 for a kilogram. To the centavo for a pack, and to 4 places for a price per
    /// base unit, where it's a fraction of one. Null while MMS has no price, or one too small to show.
    /// </summary>
    public static decimal? PriceFor(MmsSupplierPrice supplier, decimal unitSize, decimal baseUnitsPerPack)
    {
        if (supplier.Price is not > 0m || supplier.PackFactor <= 0m || unitSize <= 0m || baseUnitsPerPack <= 0m)
        {
            return null;
        }

        var withVat = supplier.Price.Value * (1m + supplier.VatRate / 100m);
        var price = Math.Round(withVat * baseUnitsPerPack / (supplier.PackFactor * unitSize), baseUnitsPerPack > 1m ? 2 : 4, MidpointRounding.AwayFromZero);
        return price > 0m ? price : null;
    }

    /// <summary>
    /// How many of the material's base units one of an MMS item's standard units is, when that's known without typing it: the
    /// base unit itself, or a standard unit of its kind (a kilogram of an ingredient). Null for a tray or a tin, whose contents
    /// are the material's own.
    /// </summary>
    public static decimal? UnitSizeOf(string mmsUnit, RawMaterialType type, UnitOfMeasure? baseUnit)
    {
        var unit = mmsUnit.Trim();
        var (name, abbreviation) = type == RawMaterialType.Ingredient ? ("gram", "g") : (baseUnit?.Name ?? string.Empty, baseUnit?.Abbreviation ?? string.Empty);
        return IsNamed(unit, name) || IsNamed(unit, abbreviation)
            ? 1m
            : StandardUnitRules.BaseUnitsPerUnit(new UnitOfMeasure { Name = unit, Abbreviation = unit }, type, baseUnit);
    }

    public static void EnsureValid(MmsMatch match)
    {
        if (match.UnitSize <= 0m)
        {
            throw new BusinessRuleException($"Say how much one unit of \"{match.Name}\" is, above 0.");
        }
    }

    /// <summary>Refuses an item of MMS's that another raw material has: it's one thing in the warehouse, so it's one material here.</summary>
    public static BusinessRuleException TakenBy(string match, string material) =>
        new($"\"{match}\" is matched to {material} already. An item in TinapayanMMS is one raw material here: take it off {material} first.");

    /// <summary>The change from <paramref name="before"/> to <paramref name="after"/> in percent: 1,180 to 1,239 is 5%.</summary>
    public static decimal ChangePercent(decimal before, decimal after) => PriceChangeRules.ChangePercent(before, after);

    private static bool IsNamed(string unit, string name) => string.Equals(unit, name, StringComparison.OrdinalIgnoreCase);
}
