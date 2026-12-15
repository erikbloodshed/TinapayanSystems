using System.Globalization;
using Tinapayan.Shared.Core.Rules;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// An item's units (docs/adr/0021): a quantity typed in one of them, as standard units, and a price per one unit as a
/// price per another. Every rounding is to 4 decimals, half away from zero. TinapayanHub's Rescale.
/// </summary>
public static class UnitConversionRules
{
    public const int Decimals = 4;

    /// <summary>The most standard units one unit can be, and the least.</summary>
    public const decimal MaxFactor = 1_000_000m;
    public const decimal MinFactor = 0.000001m;

    /// <summary><paramref name="quantity"/> of a unit worth <paramref name="factor"/> standard units, in standard units.</summary>
    public static decimal ToStandard(decimal quantity, decimal factor) => Math.Round(quantity * factor, Decimals, MidpointRounding.AwayFromZero);

    /// <summary>
    /// How far from what was meant a quantity typed to 4 places in a unit worth <paramref name="factor"/> standard units can
    /// come once in standard units: half a step in its unit, and half a step more as it's rounded. 11 pcs typed as 3.6667
    /// packs of 3 is 11.0001.
    /// </summary>
    public static decimal RoundingOf(decimal factor) => 0.00005m * Math.Max(factor, 0m) + 0.00005m;

    /// <summary>A price per one unit worth <paramref name="fromFactor"/>, as a price per one worth <paramref name="toFactor"/>.</summary>
    public static decimal Rescale(decimal unitPrice, decimal fromFactor, decimal toFactor) =>
        fromFactor <= 0m ? unitPrice : Math.Round(unitPrice * toFactor / fromFactor, Decimals, MidpointRounding.AwayFromZero);

    /// <summary>What a unit is worth, as the pickers show it: "sack (= 25 kg)"; the standard unit alone as itself.</summary>
    public static string Describe(string unit, decimal factor, string standardUnit) =>
        factor == 1m && string.Equals(unit, standardUnit, StringComparison.Ordinal)
            ? unit
            : string.Create(CultureInfo.InvariantCulture, $"{unit} (= {factor.Normalize():#,0.######} {standardUnit})");

    /// <summary>The factor as it's kept: refused unless it's above 0 and at most a million, with at most 6 decimals.</summary>
    public static decimal StoredFactor(decimal factor, string unit)
    {
        if (factor is < MinFactor or > MaxFactor || decimal.Round(factor, 6, MidpointRounding.AwayFromZero) != factor)
        {
            throw new BusinessRuleException($"How many standard units one {unit} is must be above 0, at most a million, with at most 6 decimals.");
        }

        return factor;
    }

    private static decimal Normalize(this decimal value) => value / 1.000000000000000000000000000000000m;
}
