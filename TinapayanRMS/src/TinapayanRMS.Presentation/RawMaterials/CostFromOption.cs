using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A choice in Raw Materials' Basis picker: the supplier and brand a purchased material's cost comes from, or neither for
/// the dearest price. A pair picked whose prices have all gone is still offered, saying the dearest is used meanwhile.
/// </summary>
public sealed record CostFromOption(string? Supplier, string? Brand, bool HasPrice = true)
{
    /// <summary>The dearest price, whoever it's from.</summary>
    public static CostFromOption Dearest { get; } = new(null, null);

    public bool IsDearest => !RawMaterialRules.IsPreferring(Supplier, Brand);

    public string Label =>
        RawMaterialRules.SourceName(Supplier, Brand) is not { } name ? "Dearest price"
        : HasPrice ? name
        : $"{name} (no price: the dearest is used)";

    /// <summary>Whether this is the pair <paramref name="supplier"/> and <paramref name="brand"/>, matched as brands are.</summary>
    public bool Is(string? supplier, string? brand) => RawMaterialRules.IsSamePick(Supplier, Brand, supplier, brand);
}
