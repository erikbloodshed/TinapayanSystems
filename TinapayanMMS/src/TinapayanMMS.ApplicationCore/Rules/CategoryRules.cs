using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// An item category's code format, and the next code it gives (Settings → Categories): a run of # where the number goes,
/// padded to as many digits. TinapayanSMS's ProductCategoryRules, for items.
/// </summary>
public static class CategoryRules
{
    public const char DigitMark = '#';

    public const int MaxDigits = 9;

    private const string OneRunText = "A code format has one run of # where the number goes, such as FLR-####.";

    /// <summary>The format as it's kept: trimmed, or null when empty; refused unless it has one run of # of at most nine.</summary>
    public static string? StoredFormat(string? format)
    {
        var stored = TextRules.Optional(format, ItemCategory.CodeFormatMaxLength, "a code format");
        if (stored is null)
        {
            return null;
        }

        var parts = Parse(stored) ?? throw new BusinessRuleException(OneRunText);
        return parts.Digits <= MaxDigits ? stored : throw new BusinessRuleException($"A code format's number can have at most {MaxDigits} digits.");
    }

    /// <summary>The code after the highest of <paramref name="codes"/> that fits <paramref name="format"/>; null with no format.</summary>
    public static string? NextCode(string? format, IEnumerable<string> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        if (string.IsNullOrWhiteSpace(format) || Parse(format.Trim()) is not { Digits: <= MaxDigits } parts)
        {
            return null;
        }

        var next = codes.Select(code => NumberIn(code.Trim(), parts)).DefaultIfEmpty(0).Max() + 1;
        return parts.Prefix + next.ToString(new string('0', parts.Digits), CultureInfo.InvariantCulture) + parts.Suffix;
    }

    /// <summary>A format to start a new category with, from its name: "Flour" suggests FLO-####.</summary>
    public static string SuggestFormat(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var letters = new string([.. name.Where(char.IsLetterOrDigit).Take(3)]).ToUpperInvariant();
        return letters.Length == 0 ? "####" : $"{letters}-####";
    }

    private sealed record Parts(string Prefix, int Digits, string Suffix);

    // The text before the run of #, how long it is, and the text after it; null with no # or more than one run.
    private static Parts? Parse(string format)
    {
        var start = format.IndexOf(DigitMark, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var end = start;
        while (end < format.Length && format[end] == DigitMark)
        {
            end++;
        }

        return format.IndexOf(DigitMark, end) >= 0 ? null : new Parts(format[..start], end - start, format[end..]);
    }

    // The number in a code that fits the format; 0 for one that doesn't.
    private static long NumberIn(string code, Parts parts)
    {
        if (code.Length <= parts.Prefix.Length + parts.Suffix.Length
            || !code.StartsWith(parts.Prefix, StringComparison.OrdinalIgnoreCase)
            || !code.EndsWith(parts.Suffix, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var digits = code.AsSpan(parts.Prefix.Length, code.Length - parts.Prefix.Length - parts.Suffix.Length);
        return digits.Length <= MaxDigits && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }
}
