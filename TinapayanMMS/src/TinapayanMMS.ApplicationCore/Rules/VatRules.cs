using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A VAT type to pick, in words.</summary>
public sealed record VatChoice(VatType Type, string Name);

/// <summary>How prices stand to VAT (docs/adr/0051): none, added on top, or in the price already.</summary>
public static class VatRules
{
    public static IReadOnlyList<VatType> Types { get; } = [VatType.NoVat, VatType.Inclusive, VatType.Exclusive];

    public static IReadOnlyList<VatChoice> Choices { get; } = [.. Types.Select(t => new VatChoice(t, Words(t)))];

    /// <summary>A type as the screens and the files say it.</summary>
    public static string Words(VatType type) => type switch
    {
        VatType.Inclusive => "VAT Inclusive",
        VatType.Exclusive => "VAT Exclusive",
        _ => "No VAT",
    };

    /// <summary>A type from its words, case and spaces aside ("inclusive" too); none from an empty one; refused with why.</summary>
    public static VatType? TypeOf(string column, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return new string([.. text.Where(char.IsLetter)]).ToUpperInvariant() switch
        {
            "NOVAT" => VatType.NoVat,
            "VATINCLUSIVE" or "INCLUSIVE" => VatType.Inclusive,
            "VATEXCLUSIVE" or "EXCLUSIVE" => VatType.Exclusive,
            _ => throw new BusinessRuleException($"{column} is No VAT, VAT Inclusive or VAT Exclusive, not {text}."),
        };
    }

    /// <summary>A price's type: as it was said, else its supplier's by the rate of their taxing scheme, added on top where there's one.</summary>
    public static VatType Of(VatType? own, decimal supplierRate) => own ?? (supplierRate > 0m ? VatType.Exclusive : VatType.NoVat);

    /// <summary>What a supplier's order starts as: No VAT without a rate; else as their last order with any had it, on top when none did.</summary>
    public static VatType StartOf(decimal supplierRate, bool lastIncluded) =>
        supplierRate <= 0m ? VatType.NoVat : lastIncluded ? VatType.Inclusive : VatType.Exclusive;

    /// <summary>What is paid for a price of a type, any VAT in it: what a supplier's last price is kept as (docs/adr/0053).</summary>
    public static decimal Paid(decimal price, VatType type, decimal rate) => Convert(price, type, VatType.Inclusive, rate);

    /// <summary>The rate VAT is added at to a supplier's price that's without it: their scheme's, else the shop's first in use that has one.</summary>
    public static decimal AddedRate(int? supplierSchemeId, IReadOnlyList<TaxingScheme> schemes)
    {
        ArgumentNullException.ThrowIfNull(schemes);
        var rated = schemes.Where(t => t.IsActive && t.Rate > 0m).OrderBy(t => t.Id).ToList();
        return (rated.Find(t => t.Id == supplierSchemeId) ?? rated.FirstOrDefault())?.Rate ?? 0m;
    }

    /// <summary>
    /// A price of one type as an order of another has it, at <paramref name="rate"/> percent: VAT taken out of an inclusive
    /// one or put into an exclusive one. To or from No VAT it stays as it is.
    /// </summary>
    public static decimal Convert(decimal price, VatType from, VatType to, decimal rate) => (from, to) switch
    {
        (VatType.Inclusive, VatType.Exclusive) => Rounded(price * 100m / (100m + rate)),
        (VatType.Exclusive, VatType.Inclusive) => Rounded(price * (100m + rate) / 100m),
        _ => price,
    };

    private static decimal Rounded(decimal price) => Math.Round(price, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
}
