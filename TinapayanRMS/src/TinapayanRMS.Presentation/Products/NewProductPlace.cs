using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// Where Save files the new product the Products screen's form holds (through ProductsState.NewProductPlace): the user's
/// folder it was started in, or the one that was in once it's deleted. The list's new row starts there, and the header's tag
/// names it (ProductsState.NewProductTag). Revert keeps it.
/// </summary>
public sealed class NewProductPlace : ObservableState
{
    private int? _folderId;
    /// <summary>The user's folder the product was started in; null for the top of the list.</summary>
    public int? FolderId
    {
        get => _folderId;
        private set => RaiseAndSetIfChanged(ref _folderId, value);
    }

    /// <summary>
    /// A new product goes in the user's folder <paramref name="folderId"/>, or at the top of the list for none.
    /// </summary>
    public void StartNew(int? folderId) => FolderId = folderId;

    /// <summary>A folder was deleted: a product started in it goes in the folder it was in, <paramref name="parentId"/>.</summary>
    public void FolderDeleted(int folderId, int? parentId)
    {
        if (FolderId == folderId)
        {
            FolderId = parentId;
        }
    }

    /// <summary>
    /// The folder a row of the Products list puts something new started from it in (the list's New Product, New Composite
    /// Product and New Folder, from the row picked): itself, or a product's. Null, the top of the list, for the Deleted
    /// folder, a deleted product, a row still being named, or no row.
    /// </summary>
    public static int? Of(object? row) => row switch
    {
        ProductFolderNode { IsDeletedFolder: false, IsNewFolder: false } folder => folder.FolderId,
        ProductLeafNode { IsDeleted: false, IsNew: false } leaf => leaf.Product.FolderId,
        _ => null,
    };
}
