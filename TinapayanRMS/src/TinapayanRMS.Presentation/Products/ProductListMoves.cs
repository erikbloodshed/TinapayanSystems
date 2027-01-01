using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>What Undo on the Products list's notice bar puts back: products moved, or a folder.</summary>
internal closed record MoveUndo
{
    /// <summary>The products moved, each where it was before.</summary>
    public sealed record Products(IReadOnlyList<ProductMove> Back) : MoveUndo;

    /// <summary>A folder moved, where it was before.</summary>
    public sealed record Folder(ProductFolderMove Back) : MoveUndo;
}

/// <summary>What the Products list's notice bar says a move of products did.</summary>
internal static class ProductMoveNotice
{
    /// <summary>
    /// "Moved Pandesal to Breads › Holiday", "Moved 3 products to Products" (the top of the list), or "Moved 3 products" for
    /// moves to several folders. <paramref name="nameOf"/> gives a product's name by its id.
    /// </summary>
    public static string For(IReadOnlyList<ProductMove> moves, IReadOnlyList<ProductFolder> folders, Func<int, string?> nameOf)
    {
        var what = (moves.Count == 1 ? nameOf(moves[0].ProductId) : null) ?? $"{moves.Count} products";
        var folderId = moves[0].FolderId;
        return moves.All(m => m.FolderId == folderId)
            ? $"Moved {what} to {ProductFolderRules.PathTitle(folders, folderId)}"
            : $"Moved {what}";
    }
}
