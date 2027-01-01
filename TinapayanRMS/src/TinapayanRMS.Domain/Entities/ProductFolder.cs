namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// A folder of the Products list, made and named by the user, as in a file explorer: it holds products (Product.FolderId)
/// and other folders (ParentId), as deep as wanted. It isn't a category: a product's category is its own, and the list's
/// search in categories finds a category's products wherever they're filed.
/// </summary>
public sealed class ProductFolder
{
    public int Id { get; set; }

    /// <summary>Unique among the folders beside it (in the same folder, or at the top), whatever its case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The folder it's in, or null for one at the top of the list.</summary>
    public int? ParentId { get; set; }
}
