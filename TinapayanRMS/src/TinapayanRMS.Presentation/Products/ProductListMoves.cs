using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.Presentation.Products;

/// <summary>What Undo on the Products list's notice bar puts back: products moved, or a folder.</summary>
internal closed record MoveUndo
{
    /// <summary>The products moved, each where it was before.</summary>
    public sealed record Products(IReadOnlyList<ProductMove> Back) : MoveUndo;

    /// <summary>A folder moved, where it was before.</summary>
    public sealed record Folder(ProductFolderMove Back) : MoveUndo;
}
