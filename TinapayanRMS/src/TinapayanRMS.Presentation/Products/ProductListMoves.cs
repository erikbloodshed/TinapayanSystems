using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// What a move in the Products list does (a drop, Paste, Move to, or the notice bar's Undo of one): products put in other
/// folders, and folders put elsewhere with all they hold, saved together or not at all.
/// </summary>
public sealed record ProductListMove(IReadOnlyList<ProductMove> Products, IReadOnlyList<ProductFolderMove> Folders);

/// <summary>What the Products list's notice bar says a move did.</summary>
internal static class ProductMoveNotice
{
    /// <summary>
    /// "Moved Pandesal to Breads › Holiday", "Moved 3 products to Products" (the top of the list), or "Moved 3 items to
    /// Cakes" for folders with products. <paramref name="nameOf"/> gives a product's name by its id.
    /// </summary>
    public static string For(ProductListMove move, IReadOnlyList<ProductFolder> folders, Func<int, string?> nameOf)
    {
        var what = move switch
        {
            { Products: [var one], Folders: [] } when nameOf(one.ProductId) is { } name => name,
            { Products: [], Folders: [var one] } when folders.FirstOrDefault(f => f.Id == one.FolderId) is { } folder => folder.Name,
            { Folders: [] } => $"{move.Products.Count} products",
            { Products: [] } => $"{move.Folders.Count} folders",
            _ => $"{move.Products.Count + move.Folders.Count} items",
        };
        List<int?> into = [.. move.Products.Select(m => m.FolderId).Concat(move.Folders.Select(m => m.ParentId)).Distinct()];
        return into is [var folderId] ? $"Moved {what} to {ProductFolderRules.PathTitle(folders, folderId)}" : $"Moved {what}";
    }
}
