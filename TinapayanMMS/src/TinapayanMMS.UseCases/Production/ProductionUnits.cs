using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.UseCases.Production;

/// <summary>
/// The unit production's quantities are told in (docs/adr/0038): TinapayanRMS's grams for an item the warehouse counts in
/// kilograms, as its import makes every ingredient (docs/adr/0020), and the item's own standard unit for any other. A kilogram
/// is always 1,000 grams, so nothing is guessed at; no other unit is converted.
/// </summary>
internal sealed class ProductionUnits(IReadOnlyDictionary<int, string> unitOf)
{
    private const string Gram = "g";
    private const decimal GramsPerKilogram = 1000m;

    /// <summary>The item's own standard unit, as MMS shows it.</summary>
    public string StandardOf(Item item) => unitOf[item.StandardUnitId];

    public string ToldIn(Item item) => IsInKilograms(item) ? Gram : StandardOf(item);

    /// <summary>A quantity in the item's standard unit, as production is told it.</summary>
    public decimal Tell(Item item, decimal standard) => IsInKilograms(item) ? standard * GramsPerKilogram : standard;

    /// <summary>What's asked for, in the item's standard unit: up to the next 0.1 g, so production is never sent less than it needs.</summary>
    public decimal Ask(Item item, decimal told)
    {
        const decimal steps = 10_000m;
        return IsInKilograms(item) ? Math.Ceiling(told / GramsPerKilogram * steps) / steps : told;
    }

    /// <summary>What production counted, in the item's standard unit; 0 for less than half of 0.1 g.</summary>
    public decimal Count(Item item, decimal told) =>
        IsInKilograms(item) ? Math.Round(told / GramsPerKilogram, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero) : told;

    private bool IsInKilograms(Item item) => StandardOf(item).Equals("kg", StringComparison.OrdinalIgnoreCase);
}
