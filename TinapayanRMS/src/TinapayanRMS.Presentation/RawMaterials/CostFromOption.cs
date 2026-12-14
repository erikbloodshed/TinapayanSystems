using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A choice in Raw Materials' Basis picker: the brand a purchased material's cost comes from, or none for the dearest price.
/// A brand picked whose prices have all gone is still offered, saying the dearest is used meanwhile.
/// </summary>
public sealed record CostFromOption(string? Brand, bool HasPrice = true)
{
    /// <summary>The dearest price, whatever its brand.</summary>
    public static CostFromOption Dearest { get; } = new((string?)null);

    public bool IsDearest => RawMaterialRules.NormalizeBrand(Brand) is null;

    public string Label =>
        IsDearest ? "Dearest price"
        : HasPrice ? Brand!
        : $"{Brand} (no price: the dearest is used)";

    /// <summary>Whether this is <paramref name="brand"/>, matched in any case.</summary>
    public bool Is(string? brand) => RawMaterialRules.IsSameBrand(Brand, brand);
}
