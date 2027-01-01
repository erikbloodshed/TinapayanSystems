using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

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

    /// <summary>
    /// How many of an item's new standard unit one of its old is, as a change of standard unit takes it (docs/adr/0044):
    /// refused unless it's above 0, at most a million, with at most 6 decimals.
    /// </summary>
    public static decimal StoredConversion(decimal perOld, string oldUnit, string newUnit)
    {
        if (perOld is < MinFactor or > MaxFactor || decimal.Round(perOld, 6, MidpointRounding.AwayFromZero) != perOld)
        {
            throw new BusinessRuleException($"How many {newUnit} one {oldUnit} is must be above 0, at most a million, with at most 6 decimals.");
        }

        return perOld;
    }

    /// <summary>A quantity in the old standard unit, in the new: kept as it is only when it still has at most 4 decimals and isn't too large.</summary>
    public static bool ConvertsExactly(decimal quantity, decimal perOld) => FitsQuantity(quantity * perOld);

    /// <summary>A unit's factor (old standard units in one), in new standard units: kept only when it's still a factor as it's kept.</summary>
    public static bool FactorConvertsExactly(decimal factor, decimal perOld) => FitsFactor(factor * perOld);

    /// <summary>Whether a quantity is one as it's kept, with nothing rounded: at most 4 decimals, and not too large.</summary>
    public static bool FitsQuantity(decimal quantity) =>
        decimal.Round(quantity, Decimals, MidpointRounding.AwayFromZero) == quantity && Math.Abs(quantity) <= ItemRules.MaxQuantity;

    /// <summary>Whether a factor is one as it's kept, with nothing rounded: above 0, at most a million, with at most 6 decimals.</summary>
    public static bool FitsFactor(decimal factor) =>
        factor is >= MinFactor and <= MaxFactor && decimal.Round(factor, 6, MidpointRounding.AwayFromZero) == factor;

    /// <summary>
    /// Refuses a change of standard unit when one of the item's figures wouldn't convert exactly, naming the first: what it
    /// is, where it's kept, and what it would be.
    /// </summary>
    public static void EnsureConverts(StandardUnitChange change, IEnumerable<ConvertedFigure> figures)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(figures);
        foreach (var figure in figures)
        {
            if (figure.IsFactor ? FactorConvertsExactly(figure.Value, change.PerOld) : ConvertsExactly(figure.Value, change.PerOld))
            {
                continue;
            }

            var places = figure.IsFactor ? "6 decimals" : "4 decimals";
            throw new BusinessRuleException(string.Create(
                CultureInfo.InvariantCulture,
                $"{change.ItemName} has {Shown(figure.Value)} {change.From} {figure.Where}, which would be {Shown(figure.Value * change.PerOld)} {change.To}: "
                + $"more than {places}, or more than is kept. Select a unit it converts to exactly."));
        }
    }

    /// <summary>
    /// Refuses a line whose figures, in standard units, were typed while its item was kept in <paramref name="typedIn"/>,
    /// which it no longer is: its standard unit changed under the form (docs/adr/0044). None given, none is checked.
    /// </summary>
    public static void EnsureTypedIn(int lineNumber, Item item, int? typedIn)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (typedIn is { } unit && unit != item.StandardUnitId)
        {
            throw new BusinessRuleException(
                $"Line {lineNumber}: {item.Name}'s standard unit was changed while this was typed, so what is typed of it may be in the old one. Type it again.");
        }
    }

    private static string Shown(decimal value) => value.Normalize().ToString("#,0.############", CultureInfo.InvariantCulture);

    private static decimal Normalize(this decimal value) => value / 1.000000000000000000000000000000000m;
}
