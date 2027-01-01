namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// Conversions between a unit a raw material is purchased or used in (a pack, a standard unit) and its base unit (grams for
/// an ingredient). A null factor means the quantity or price is already in the base unit.
/// </summary>
public static class UnitConversionRules
{
    /// <summary>A quantity in another unit, in base units: 2 bags of 25,000 g are 50,000 g.</summary>
    public static decimal ToBaseQuantity(decimal quantity, decimal? baseUnitsPerUnit) =>
        quantity * (baseUnitsPerUnit ?? 1m);

    /// <summary>A price for one of another unit, per base unit: ₱1,250 a 25,000 g bag is ₱0.05 a gram.</summary>
    public static decimal CostPerBaseUnit(decimal price, decimal? baseUnitsPerUnit) =>
        price / (baseUnitsPerUnit ?? 1m);
}
