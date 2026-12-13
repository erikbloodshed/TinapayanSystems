using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Trees;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// What the Products list asks of its view, on top of what any record view's list asks: the form showing and the lists as
/// the view last loaded them, and what the list's actions do to the forms holding the products they act on, and to the
/// products themselves.
/// </summary>
public interface IProductsListHost : IRecordListHost
{
    /// <summary>The product the form showing is about; null for a new one, or with no tab open.</summary>
    Product? SelectedProduct { get; }

    /// <summary>The products in the Deleted folder, as last loaded.</summary>
    IReadOnlyList<Product> DeletedProducts { get; }

    /// <summary>The user's folders, in both stages, as last read: the list reads them again after a change of its own.</summary>
    IReadOnlyList<ProductFolder> Folders { get; set; }

    /// <summary>The form showing is a composite product's.</summary>
    bool IsEditingComposite { get; }

    /// <summary>Where the form showing files its new product, which the new product's row is filed under; null with no tab open.</summary>
    NewProductPlace? NewProductPlace { get; }

    /// <summary>Reads the view's lists again (its LoadCommand), keeping every form and what's typed into it.</summary>
    Task LoadAsync();

    /// <summary>A product's row picked in the list: it shows in its tab, or the preview tab.</summary>
    void Pick(Product product);

    /// <summary>A product's row double-clicked in the list: it shows in a tab that stays, not the preview tab.</summary>
    void KeepOpen(Product product);

    /// <summary>A fresh form for a new product (a composite one with <paramref name="isComposite"/>), filed in <paramref name="stage"/> and <paramref name="folderId"/>, or Settings' stage for none, in the preview tab.</summary>
    void StartNew(ProductStage? stage, int? folderId, bool isComposite);

    /// <summary>The name typed into the new product's row: the form showing, as New left it, is saved under it, and opened.</summary>
    Task SaveNewAsync(string name);

    /// <summary>The name typed into a new composite's row goes into the form showing, as typed there: one undo step.</summary>
    void NameNew(string name);

    /// <summary>The new product's row went with Esc: the name its form was given goes too, as no edit of the user's.</summary>
    void ClearNewName();

    /// <summary><paramref name="product"/>, as it was, renamed in the list, saved: a form holding it, and its undo steps, take the name as given.</summary>
    void Renamed(Product product, string name);

    /// <summary>The products a move took, read again, within the refresh that files them: each form's product is re-pointed at its fresh copy.</summary>
    void ShowMoved(IReadOnlyList<Product> moved);

    /// <summary>Whether a form holds one of <paramref name="ids"/> with nothing typed, which a load then reads again as it's saved now.</summary>
    bool ShowsUnchanged(IReadOnlyCollection<int> ids);

    /// <summary>A folder of the user's was deleted, what it held moved to <paramref name="parentId"/>: each form's new product filed there goes there too.</summary>
    void FolderDeleted(int folderId, int? parentId);

    /// <summary>Clones <paramref name="product"/> as saved under <paramref name="name"/>, as the Clone tab does, and opens the clone.</summary>
    Task CloneAsync(Product product, string name);

    /// <summary>Makes a variant of <paramref name="product"/> named <paramref name="name"/>, as the Clone tab does, and opens it.</summary>
    Task CreateVariantAsync(Product product, string name);

    /// <summary>Moves the product to the Deleted folder once it's confirmed, as the header's Delete does.</summary>
    Task DeleteAsync(Product product);

    /// <summary>Takes a product out of the Deleted folder and opens it.</summary>
    Task RestoreAsync(Product product);

    /// <summary>Deletes a product in the Deleted folder for good, once it's confirmed.</summary>
    Task DeletePermanentlyAsync(Product product);

    /// <summary>
    /// Add Tags on the products picked in the list (or the one its menu was opened on): asks which tags, then adds them to
    /// each at once, beside the tags it carries (ProductListTags.AddCommand).
    /// </summary>
    ScreenCommand<IReadOnlyList<Product>> AddTagsCommand { get; }

    /// <summary>Remove Tags on the products picked in the list: asks which of their tags, then takes them off each at once (ProductListTags.RemoveCommand).</summary>
    ScreenCommand<IReadOnlyList<Product>> RemoveTagsCommand { get; }

    /// <summary>Sets the products' costing to Settings' costing defaults, once it's confirmed.</summary>
    Task ApplyCostingDefaultsAsync(IReadOnlyList<Product> products);

    /// <summary>Asks the Print dialog to print <paramref name="scope"/> (the screen's PrintRequests).</summary>
    void Print(PrintScope scope);
}
