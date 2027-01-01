using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// Where Save files the new product the Products screen's form holds (through ProductsState.NewProductPlace): the folder the
/// list was in as it was started (CurrentFolder), following the list until something is typed, or the folder that one was
/// in once it's deleted. The list's new row starts there, and the header's tag names it (ProductsState.NewProductTag).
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
}
