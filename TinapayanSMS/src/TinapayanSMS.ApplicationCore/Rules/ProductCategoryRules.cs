using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>
/// What a product category must hold to be saved, and the code its format gives a new product: in a code format, one run
/// of # is the number, padded to as many digits, and the rest is kept as typed. BRD-#### gives BRD-0001 to the first
/// product in it, and to each one after, the number after the highest of the products' codes it fits.
/// </summary>
public static class ProductCategoryRules
{
    /// <summary>What stands for a digit of the number in a code format.</summary>
    public const char DigitMark = '#';

    /// <summary>The most digits a code format's number has: nine, so it's always an int's.</summary>
    public const int MaxDigits = 9;

    private const string OneRunText = "A code format has one run of # where the number goes, such as BRD-####.";

    public static void EnsureValid(ProductCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        CustomerRules.Require(category.Name, ProductCategory.NameMaxLength, "The category's name");
        EnsureValidFormat(category.CodeFormat);
    }

    /// <summary>Refuses a code format that isn't blank and isn't one run of # among at most 30 characters, with why.</summary>
    public static void EnsureValidFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return;
        }

        CustomerRules.Limit(format, ProductCategory.CodeFormatMaxLength, "The code format");
        if (Parse(format.Trim()) is not { } parts)
        {
            throw new BusinessRuleException(OneRunText);
        }

        if (parts.Digits > MaxDigits)
        {
            throw new BusinessRuleException($"A code format's number can have at most {MaxDigits} digits.");
        }
    }

    /// <summary>
    /// The code a new product takes from <paramref name="format"/>: the number after the highest of <paramref name="codes"/>
    /// that fit it (its text around the number, in any case, and digits between), from 1, padded to the format's digits.
    /// Null for a blank format, or one that isn't valid.
    /// </summary>
    public static string? NextCode(string? format, IEnumerable<string> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        if (string.IsNullOrWhiteSpace(format) || Parse(format.Trim()) is not { Digits: <= MaxDigits } parts)
        {
            return null;
        }

        var highest = codes.Select(code => NumberIn(code.Trim(), parts)).DefaultIfEmpty(0).Max();
        var next = highest + 1;
        return parts.Prefix + next.ToString(new string('0', parts.Digits), CultureInfo.InvariantCulture) + parts.Suffix;
    }

    /// <summary>
    /// The code format a new category named <paramref name="name"/> is offered: the first three of its letters and digits
    /// in capitals, a hyphen and four digits. "Breads" is BRE-####.
    /// </summary>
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
        return digits.Length <= 18 && !digits.ContainsAnyExceptInRange('0', '9') && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;
    }
}
