namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// Who a purchased raw material is bought from (Divisoria Trading), kept once in Settings → Suppliers and picked in the
/// Purchase Cost Setup's Supplier column, so a supplier is spelt one way everywhere and renaming it renames it on every
/// price, price history entry and Basis that names it. Only its name, for now.
/// </summary>
public sealed class Supplier
{
    public int Id { get; set; }

    /// <summary>Unique, in any case.</summary>
    public string Name { get; set; } = string.Empty;
}
