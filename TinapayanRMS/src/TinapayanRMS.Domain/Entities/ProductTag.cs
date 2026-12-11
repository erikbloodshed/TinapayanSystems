namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// A label any number of products can carry (Holiday, Best seller, Gift box), to find them together across their
/// categories and folders: the Products list's tag filter, the Print dialog's Tags and the Price Simulator's. A product
/// carries any number of them (<see cref="ProductTagLink"/>). Neither its costing nor its versions read it.
/// </summary>
public sealed class ProductTag
{
    public int Id { get; set; }

    /// <summary>Unique, in any case.</summary>
    public string Name { get; set; } = string.Empty;
}
