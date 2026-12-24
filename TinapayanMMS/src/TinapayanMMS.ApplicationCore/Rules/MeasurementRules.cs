using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>An item's weight and dimensions (docs/adr/0040): checked as they're kept, and as a file writes them, "360 g".</summary>
public static class MeasurementRules
{
    public const decimal Max = 1_000_000m;

    public static IReadOnlyList<WeightUnit> WeightUnits { get; } = [WeightUnit.Gram, WeightUnit.Kilogram];

    public static IReadOnlyList<LengthUnit> LengthUnits { get; } = [LengthUnit.Millimeter, LengthUnit.Centimeter, LengthUnit.Meter, LengthUnit.Inch];

    public static string TextOf(WeightUnit unit) => unit switch
    {
        WeightUnit.Gram => "g",
        WeightUnit.Kilogram => "kg",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    public static string TextOf(LengthUnit unit) => unit switch
    {
        LengthUnit.Centimeter => "cm",
        LengthUnit.Millimeter => "mm",
        LengthUnit.Meter => "m",
        LengthUnit.Inch => "in",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    /// <summary>Each measurement above 0, to 4 decimals, or none; one that's none forgets its unit.</summary>
    public static ItemMeasurements Normalize(ItemMeasurements measured)
    {
        ArgumentNullException.ThrowIfNull(measured);
        var (weight, length, width, height) = (
            Checked(measured.NetWeight, "The net weight"), Checked(measured.Length, "The length"), Checked(measured.Width, "The width"), Checked(measured.Height, "The height"));
        return new()
        {
            NetWeight = weight, NetWeightUnit = weight is null ? default : Known(measured.NetWeightUnit),
            Length = length, LengthUnit = length is null ? default : Known(measured.LengthUnit),
            Width = width, WidthUnit = width is null ? default : Known(measured.WidthUnit),
            Height = height, HeightUnit = height is null ? default : Known(measured.HeightUnit),
        };
    }

    /// <summary>Whether a unit is a weight itself, so an item kept in it needs no net weight: a kilogram is a kilogram.</summary>
    public static bool IsWeight(string unit) => WeightUnitOf(unit) is not null;

    /// <summary>The weight a unit is, when it's one: g for gram, kg for kilo; null for any other.</summary>
    public static WeightUnit? WeightUnitOf(string unit) => unit.Trim().ToUpperInvariant() switch
    {
        "G" or "GRAM" => WeightUnit.Gram,
        "KG" or "KILO" or "KILOGRAM" => WeightUnit.Kilogram,
        _ => null,
    };

    /// <summary>
    /// The net weight of one of an item's new standard unit, one of its old being <paramref name="perOld"/> of the new
    /// (docs/adr/0044): one of the old's weight divided, in its own weight unit while that keeps it exact, else in the
    /// other, else to 4 decimals in grams (kg past what's kept); null for none known, or none left once rounded.
    /// </summary>
    public static (decimal Value, WeightUnit Unit)? NetWeightAfter((decimal Value, WeightUnit Unit)? oneOld, decimal perOld)
    {
        if (oneOld is not { } old || perOld <= 0m)
        {
            return null;
        }

        var value = old.Value / perOld;
        var grams = old.Unit == WeightUnit.Kilogram ? value * 1000m : value;
        (decimal Value, WeightUnit Unit) other = old.Unit == WeightUnit.Kilogram ? (grams, WeightUnit.Gram) : (grams / 1000m, WeightUnit.Kilogram);
        foreach (var candidate in new[] { (value, old.Unit), other })
        {
            if (candidate.Item1 is > 0m and <= Max && decimal.Round(candidate.Item1, 4, MidpointRounding.AwayFromZero) == candidate.Item1)
            {
                return (candidate.Item1, candidate.Item2);
            }
        }

        (decimal Value, WeightUnit Unit) rounded = grams <= Max
            ? (Math.Round(grams, 4, MidpointRounding.AwayFromZero), WeightUnit.Gram)
            : (Math.Round(grams / 1000m, 4, MidpointRounding.AwayFromZero), WeightUnit.Kilogram);
        return rounded.Value is > 0m and <= Max ? rounded : null;
    }

    /// <summary>A measurement as a file has it: "360 g"; empty for none.</summary>
    public static string Write(decimal? value, string unit) => value is { } v ? string.Create(CultureInfo.InvariantCulture, $"{v:0.####} {unit}") : string.Empty;

    /// <summary>A weight as a file has it, "360 g" or "16kg": the number, then its unit, which it can't go without.</summary>
    public static (decimal? Value, WeightUnit Unit) ReadWeight(string column, string text) => Read(column, text, WeightUnits, TextOf);

    /// <summary>A length as a file has it: "50 m".</summary>
    public static (decimal? Value, LengthUnit Unit) ReadLength(string column, string text) => Read(column, text, LengthUnits, TextOf);

    private static (decimal? Value, TUnit Unit) Read<TUnit>(string column, string text, IReadOnlyList<TUnit> units, Func<TUnit, string> textOf)
        where TUnit : struct, Enum
    {
        var typed = text.Trim();
        if (typed.Length == 0)
        {
            return (null, default);
        }

        var number = typed.TrimEnd([.. "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ."]).TrimEnd();
        var unit = typed[number.Length..].Trim();
        foreach (var known in units)
        {
            if (unit.Equals(textOf(known), StringComparison.OrdinalIgnoreCase)
                && decimal.TryParse(number, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            {
                return (value, known);
            }
        }

        throw new BusinessRuleException($"{column} is a number and its unit ({string.Join(", ", units.Select(textOf))}), as in 360 {textOf(units[0])}, not {typed}.");
    }

    private static decimal? Checked(decimal? value, string what)
    {
        if (value is not { } typed)
        {
            return null;
        }

        var kept = Math.Round(typed, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        return kept is > 0m and <= Max ? kept : throw new BusinessRuleException($"{what} is above 0 and at most a million, or left empty.");
    }

    private static TUnit Known<TUnit>(TUnit unit)
        where TUnit : struct, Enum => Enum.IsDefined(unit) ? unit : throw new BusinessRuleException("Select the measurement's unit.");
}
