using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A choice in Raw Materials' Basis picker: the brand a purchased material's cost comes from, or none for the highest price.
/// A brand picked whose prices have all gone is still offered, saying the highest-priced is used meanwhile.
/// </summary>
public sealed record CostFromOption(string? Brand, bool HasPrice = true)
{
    /// <summary>The highest price, whatever its brand.</summary>
    public static CostFromOption HighestPriced { get; } = new((string?)null);

    public bool IsHighestPriced => RawMaterialRules.NormalizeBrand(Brand) is null;

    public string Label =>
        IsHighestPriced ? "Highest Price"
        : HasPrice ? Brand!
        : $"{Brand} (no price: the highest is used)";

    /// <summary>Whether this is <paramref name="brand"/>, matched in any case.</summary>
    public bool Is(string? brand) => RawMaterialRules.IsSameBrand(Brand, brand);
}
