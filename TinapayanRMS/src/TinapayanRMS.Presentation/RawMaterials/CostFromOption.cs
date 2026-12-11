using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A choice in Raw Materials' Basis picker: the supplier and brand a purchased material's cost comes from, or neither for
/// the dearest price. A pair picked whose prices have all gone is still offered, saying the dearest is used meanwhile. The
/// supplier is held by its id, and named as the suppliers were when the choices were made: a rename makes them again.
/// </summary>
public sealed record CostFromOption(int? SupplierId, string? SupplierName, string? Brand, bool HasPrice = true)
{
    /// <summary>The dearest price, whoever it's from.</summary>
    public static CostFromOption Dearest { get; } = new(null, null, null);

    public bool IsDearest => !RawMaterialRules.IsPreferring(SupplierId, Brand);

    public string Label =>
        IsDearest ? "Dearest price"
        : HasPrice ? Name
        : $"{Name} (no price: the dearest is used)";

    // The pair's name; a supplier no longer listed (deleted in Settings) still says it's one, so "Gold from" it never
    // reads as the "Gold" from no supplier beside it.
    private string Name => (SupplierId, SupplierName, Brand) switch
    {
        (not null, null, null) => "A supplier no longer listed",
        (not null, null, var brand) => RawMaterialRules.SourceName("a supplier no longer listed", brand)!,
        _ => RawMaterialRules.SourceName(SupplierName, Brand)!,
    };

    /// <summary>Whether this is the pair <paramref name="supplierId"/> and <paramref name="brand"/>, the brand matched in any case.</summary>
    public bool Is(int? supplierId, string? brand) => RawMaterialRules.IsSamePick(SupplierId, Brand, supplierId, brand);
}
