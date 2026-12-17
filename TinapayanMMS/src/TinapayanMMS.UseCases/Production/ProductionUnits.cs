using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.UseCases.Production;

/// <summary>
/// The unit production's quantities are told in (docs/adr/0038): TinapayanRMS's grams for an item the warehouse counts in
/// kilograms, and the item's own standard unit for any other. A kilogram
/// is always 1,000 grams, so nothing is guessed at; no other unit is converted.
/// </summary>
internal sealed class ProductionUnits(IReadOnlyDictionary<int, string> unitOf)
{
    private const string Gram = "g";
    private const decimal GramsPerKilogram = 1000m;

    /// <summary>The item's own standard unit, as MMS shows it.</summary>
    public string StandardOf(Item item) => unitOf[item.StandardUnitId];

    public string ToldIn(Item item) => ToldIn(item.StandardUnitId);

    /// <summary>The unit production is told an item in while it's kept in <paramref name="standardUnitId"/>.</summary>
    public string ToldIn(int standardUnitId) =>
        unitOf[standardUnitId] is var unit && unit.Equals("kg", StringComparison.OrdinalIgnoreCase) ? Gram : unit;

    /// <summary>How many of the unit production is told in one of <paramref name="standardUnitId"/> is: 1,000 for kg, 1 for any other.</summary>
    public decimal ToldPerStandard(int standardUnitId) => unitOf[standardUnitId].Equals("kg", StringComparison.OrdinalIgnoreCase) ? GramsPerKilogram : 1m;

    /// <summary>A quantity in the item's standard unit, as production is told it.</summary>
    public decimal Tell(Item item, decimal standard) => IsInKilograms(item) ? standard * GramsPerKilogram : standard;

    /// <summary>What production counted, in the item's standard unit; 0 for less than half of 0.1 g.</summary>
    public decimal Count(Item item, decimal told) =>
        IsInKilograms(item) ? Math.Round(told / GramsPerKilogram, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero) : told;

    private bool IsInKilograms(Item item) => StandardOf(item).Equals("kg", StringComparison.OrdinalIgnoreCase);
}
