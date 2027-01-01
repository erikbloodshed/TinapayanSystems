using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// What a price of TinapayanMMS's comes to on a brand price here (docs/adr/0029): with VAT, as the business pays it, for this
/// row's own pack, whatever pack the supplier's price is for.
/// </summary>
public static class MmsPriceRules
{
    /// <summary>
    /// The supplier's price for a pack of <paramref name="baseUnitsPerPack"/> base units: ₱1,180 a 25 kg bag before 12% VAT is
    /// ₱1,321.60 for a bag of 25,000 g, or ₱52.864 for a kilogram. To the 4 places a price is kept at, never to the centavo: a
    /// small pack's is a fraction of one, and its cost would go with it. Null while MMS has no price, or one too small to show.
    /// </summary>
    public static decimal? PriceFor(MmsSupplierPrice supplier, decimal unitSize, decimal baseUnitsPerPack)
    {
        if (supplier.Price is not > 0m || supplier.PackFactor <= 0m || unitSize <= 0m || baseUnitsPerPack <= 0m)
        {
            return null;
        }

        var withVat = supplier.Price.Value * (1m + supplier.VatRate / 100m);
        var price = Math.Round(withVat * baseUnitsPerPack / (supplier.PackFactor * unitSize), 4, MidpointRounding.AwayFromZero);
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

    /// <summary>
    /// How many of the material's base units one of <paramref name="item"/>'s standard units is, as far as TinapayanMMS says: the
    /// unit converts by itself, or what one measures there does, a tin's net weight to grams or a roll's length to millimetres.
    /// Null when it's to be typed here: a tin nobody weighed, or a ream of what's costed by the piece.
    /// </summary>
    public static MmsUnitSize? UnitSizeOf(MmsItem item, RawMaterialType type, UnitOfMeasure? baseUnit) =>
        UnitSizeOf(item.Unit, type, baseUnit) is { } converted ? new(converted, MmsSizeSource.Unit)
        : Measured(item.NetWeight, type, baseUnit) is { } weight ? new(weight, MmsSizeSource.NetWeight)
        : Measured(item.Length, type, baseUnit) is { } length ? new(length, MmsSizeSource.Length)
        : null;

    /// <summary>
    /// A match's size once a new material's base unit is another: worked out again when the item's unit converts, and else what it
    /// was in the old base unit, a 50,000 mm roll as so many inches. Null when it's neither, so the match goes.
    /// </summary>
    public static decimal? Rebased(MmsMatch match, UnitOfMeasure? before, RawMaterialType type, UnitOfMeasure? baseUnit) =>
        UnitSizeOf(match.Unit, type, baseUnit) ?? (before is null ? null : StandardUnitRules.InBaseUnits(match.UnitSize, before, type, baseUnit));

    /// <summary>
    /// How many base units a brand price's pack holds if it's the item's own, going by its name: one of the item's units (a tin), or
    /// the pack the supplier sells (a case of 48). Null for any other, a kilogram of it, say, which holds what it does whatever a
    /// tin weighs.
    /// </summary>
    public static decimal? OwnPackSize(string packName, string packAbbreviation, string unit, MmsSupplierPrice supplier, decimal unitSize)
    {
        return Is(unit) ? unitSize : Is(supplier.Pack) ? unitSize * supplier.PackFactor : null;

        bool Is(string name) => IsNamed(packName, name.Trim()) || IsNamed(packAbbreviation, name.Trim());
    }

    private static decimal? Measured(MmsMeasure? measure, RawMaterialType type, UnitOfMeasure? baseUnit) =>
        measure is { Value: > 0m } ? StandardUnitRules.InBaseUnits(measure.Value, new UnitOfMeasure { Name = measure.Unit, Abbreviation = measure.Unit }, type, baseUnit) : null;

    public static void EnsureValid(MmsMatch match)
    {
        if (match.UnitSize <= 0m)
        {
            throw new BusinessRuleException($"Specify how much one unit of \"{match.Name}\" is, above 0.");
        }
    }

    /// <summary>Refuses an item of MMS's that another raw material has: it's one thing in the warehouse, so it's one material here.</summary>
    public static BusinessRuleException TakenBy(string match, string material) =>
        new($"\"{match}\" is matched to {material} already. An item in TinapayanMMS is one raw material here: remove it from {material} first.");

    /// <summary>The change from <paramref name="before"/> to <paramref name="after"/> in percent: 1,180 to 1,239 is 5%.</summary>
    public static decimal ChangePercent(decimal before, decimal after) => PriceChangeRules.ChangePercent(before, after);

    private static bool IsNamed(string unit, string name) => string.Equals(unit, name, StringComparison.OrdinalIgnoreCase);
}
