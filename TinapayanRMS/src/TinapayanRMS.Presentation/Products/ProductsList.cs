using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using DynamicData;
using DynamicData.Binding;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// The Products list (through ProductsState.List; ProductsListCard draws it): every product, filed in the user's
/// folders, with the Deleted folder last; searched by name, category or tag; the rows picked, their menus and
/// keys, moves to other folders and their Undo, Cut and Paste, the folders themselves, and names typed in
/// place. The products, folders and categories are the view's, which loads them; what the list's actions do to the forms
/// holding the products, or to a product as a record (a clone, a delete), it asks of the view
/// (<see cref="IProductsListHost"/>).
/// </summary>
public sealed class ProductsList : RecordList, IListTreeScreen, IDisposable
{
    /// <summary>The view state key the closed folders of the Products list are kept under (IViewStateStore).</summary>
    public const string ClosedFoldersKey = "Products.ClosedFolders";

    /// <summary>
    /// The view state key the list kept its open folders under, before it kept the closed ones: read while there are no
    /// closed ones kept, so the list opens as it was left (FolderMemory.Read).
    /// </summary>
    public const string OpenFoldersKey = "Products.OpenFolders";

    /// <summary>What the name box on a folder says when pointed at.</summary>
    private const string FolderHint = "Folder name (is not a category)";

    private readonly IProductsListHost _host;
    private readonly SourceCache<Product, int> _productCache;
    private readonly ReadOnlyObservableCollection<Product> _visibleProducts;
    private readonly IProductQueries _queries;
    private readonly IProductListEditor _editor;
    private readonly FolderStateWriter _closedFoldersWriter;

    /// <summary>Where what the last move took was before it: what Undo on the notice puts back. Null with nothing to undo.</summary>
    private ProductListMove? _moveUndo;

    /// <summary>Each change to the search or what it looks in, what the list's filter follows (SearchText, Filters).</summary>
    private readonly BehaviorSubject<System.Reactive.Unit> _filterChanges = new(System.Reactive.Unit.Default);

    /// <param name="host">The view, which the list asks for the form showing, the lists it loaded, and what to do to them.</param>
    /// <param name="productCache">The view's products, which the list searches, filters and moves.</param>
    /// <param name="categoryCache">The view's categories, whose changes a category search follows.</param>
    /// <param name="categories">Every category, by name, as the view binds them: the names a category search looks in (Filters).</param>
    /// <param name="queries">What the list reads again after a move: the folders, and the products moved.</param>
    /// <param name="editor">What the list's moves, renames and folders write.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1506:Avoid excessive class coupling", Justification = "Baseline of 2026-11-20 (ADR 0004): split it when it next changes for another reason.")]
    public ProductsList(
        IProductsListHost host,
        SourceCache<Product, int> productCache,
        SourceCache<ProductCategory, int> categoryCache,
        IReadOnlyList<ProductCategory> categories,
        IProductQueries queries,
        IProductListEditor editor,
        IViewStateStore viewStateStore)
    {
        _host = host;
        _productCache = productCache;
        Filters = new ProductListFilters(categories, FilterChanged);
        _queries = queries;
        _editor = editor;

        // The list's folders open as they were left last time, a folder new since included, and the ones closed are written
        // for next time (FolderStateWriter); Dispose writes any change still waiting.
        ProductTree = new ProductTree(FolderMemory.Read(viewStateStore, ClosedFoldersKey, OpenFoldersKey));
        CurrentFolder = new CurrentFolder(
            ProductTree,
            SelectedTreeNodes,
            () => _host is { SelectedProduct: null, IsDirty: true } ? _host.NewProductPlace : null,
            CurrentFolderChanged);
        _closedFoldersWriter = new FolderStateWriter(viewStateStore, ClosedFoldersKey, ProductTree.ExpansionChanged, ProductTree.ClosedFolderKeys);

        // A product shows when what's searched for is in what the search looks in: its name, its category's or its tags'.
        var listFilter = _filterChanges
            .Select(_ => (Text: SearchText.Trim(), Filters.Picks))
            .DistinctUntilChanged()
            .Select(f => (Func<Product, bool>)(p => Matches(p, f.Text, f.Picks)));

        // The list's tree follows both lists once each change has reached them: a product added, removed, renamed, moved or
        // filtered out, and a category added, renamed or deleted, whose name a category search looks in. The screen binds
        // the categories first, so the search reads them changed.
        categoryCache.Connect()
            .Subscribe(_ =>
            {
                Filters.TakeCategories();
                RefreshTree();
            });

        productCache.Connect()
            .Filter(listFilter)
            .SortAndBind(out _visibleProducts, SortExpressionComparer<Product>.Ascending(p => p.Name))
            .Subscribe(_ => RefreshTree());

        // The search decides whether empty folders show, even when they leave the same products
        // showing (FilterChanged).
        RefreshTree();

        // The list's commands, each run on the folder or product its menu was opened on (TreeMenuFor). A move and its
        // Undo run one at a time (IsMoving).
        MoveCommand = new ScreenCommand<ProductListMove>(move => host.RunSafelyAsync(() => MoveAsync(move, isUndo: false)), _ => !IsMoving);
        CutCommand = ScreenCommand.Of<IReadOnlyList<ProductTreeNode>>(nodes => CutNodes = CanDrag(nodes) && nodes.Count > 0 ? [.. nodes] : []);
        PasteCommand = new ScreenCommand<ProductTreeNode>(PasteAsync);
        ClearCutCommand = ScreenCommand.Of(() => CutNodes = []);
        ApplyCostingDefaultsCommand = new ScreenCommand<IReadOnlyList<Product>>(host.ApplyCostingDefaultsAsync);
        UndoMoveCommand = new ScreenCommand(() => host.RunSafelyAsync(UndoMoveAsync), () => MoveNotice is not null && !IsMoving);

        // A new product replaces the one showing, so its unsaved changes are asked about first.
        NewProductInCommand = new ScreenCommand<ProductFolderNode?>(folder => NewInPlaceAsync(folder, isComposite: false), CanPutIn);
        NewCompositeProductInCommand = new ScreenCommand<ProductFolderNode?>(folder => NewInPlaceAsync(folder, isComposite: true), CanPutIn);
        RenameProductCommand = ScreenCommand.Of<ProductLeafNode>(BeginRenameProduct);
        CloneProductCommand = new ScreenCommand<ProductLeafNode>(leaf => MakeFromWithPromptAsync(
            leaf,
            new TextPromptRequest("Clone Product", "Name", $"{leaf.Product.Name} Copy", $"Copy of {leaf.Product.Name} as last saved."),
            host.CloneAsync));
        CreateVariantOfCommand = new ScreenCommand<ProductLeafNode>(leaf => MakeFromWithPromptAsync(
            leaf,
            new TextPromptRequest("Create Variant", "Name", $"{leaf.Product.Name} Copy", $"Links {leaf.Product.Name}'s recipe, without its packaging."),
            host.CreateVariantAsync));
        DeleteProductsCommand = new ScreenCommand<IReadOnlyList<Product>>(host.DeleteAsync);
        RestoreProductCommand = new ScreenCommand<ProductLeafNode>(leaf => host.RestoreAsync(leaf.Product));
        DeletePermanentlyCommand = new ScreenCommand<ProductLeafNode>(leaf => host.DeletePermanentlyAsync(leaf.Product));
        NewFolderCommand = ScreenCommand.Of<ProductFolderNode?>(BeginNewFolder, CanPutIn);
        RenameFolderCommand = ScreenCommand.Of<ProductFolderNode>(BeginRenameFolder);
        DeleteFolderCommand = new ScreenCommand<ProductFolderNode>(DeleteFolderAsync);
        ExpandAllCommand = ScreenCommand.Of<ProductFolderNode?>(ProductTree.ExpandAll);
        PrintFolderCommand = ScreenCommand.Of<ProductFolderNode>(folder => host.Print(PrintScope.Folder.Of(folder)));
        PrintProductsCommand = ScreenCommand.Of<IReadOnlyList<Product>>(products => host.Print(PrintScope.Products.Of(products)));
        PrintAllCommand = ScreenCommand.Of(() => host.Print(new PrintScope.AllProducts()));
        CollapseAllCommand = ScreenCommand.Of<ProductFolderNode?>(ProductTree.CollapseAll);
    }

    /// <summary>The Products list (ProductsListCard): VisibleProducts filed in the user's folders.</summary>
    public ProductTree ProductTree { get; }

    /// <summary>The folder the list is in, which its path line shows, and where what New makes goes.</summary>
    public CurrentFolder CurrentFolder { get; }

    /// <summary>The products the list shows: those whose name, category or tags (Filters) hold SearchText.</summary>
    public ReadOnlyObservableCollection<Product> VisibleProducts => _visibleProducts;

    /// <summary>The products picked in the list, in the order they were picked, deleted ones left out.</summary>
    public IReadOnlyList<ProductLeafNode> SelectedTreeProducts => [.. SelectedTreeNodes.OfType<ProductLeafNode>().Where(l => !l.IsDeleted && !l.IsNew)];

    private string _searchText = string.Empty;
    /// <summary>What's typed into the list's search: the products whose name holds it show (FilterChanged).</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value))
            {
                FilterChanged();
            }
        }
    }

    /// <summary>The picker beside the search that says what it looks in: products, categories or tags.</summary>
    public ProductListFilters Filters { get; }

    /// <summary>
    /// The search or what it looks in changed: the list shows what it finds, and it decides whether empty folders show, even
    /// when it leaves the same products showing. A name being typed into a row is given up first: the search may hide the
    /// row. The page watches the list, not the parts in it (ScreenBase), so the list tells of the picker's change as its own.
    /// </summary>
    private void FilterChanged()
    {
        RaisePropertyChanged(nameof(Filters));
        _filterChanges.OnNext(System.Reactive.Unit.Default);
        CancelTreeName();
        RefreshTree();
    }

    /// <summary>Whether the list shows only some products: a search typed, in whatever it looks in (Filters).</summary>
    private bool IsListFiltered => SearchText.Trim().Length > 0;

    private IReadOnlyList<ProductTreeNode> _cutNodes = [];
    /// <summary>
    /// The rows Cut (Ctrl+X) took, as in a file explorer: products and folders of the user's, faded in the list until
    /// Paste (Ctrl+V) moves them, Esc forgets them, or another Cut takes their place. Nothing is saved until the paste.
    /// </summary>
    public IReadOnlyList<ProductTreeNode> CutNodes
    {
        get => _cutNodes;
        private set => RaiseAndSetIfChanged(ref _cutNodes, value);
    }

    /// <summary>
    /// Products put in other folders of the list, and folders put elsewhere with all they hold, by a drag, Paste or Move to:
    /// saved together straight away, with no Save (IProductListEditor.MoveAsync), and said on the list's notice bar with an
    /// Undo (MoveNotice). A product's category stays as it is, and the form's Save never writes a saved product's folder, so
    /// whatever is typed into the form stays as it is.
    /// </summary>
    public ScreenCommand<ProductListMove> MoveCommand { get; }

    /// <summary>Cut on the list: the products picked (or the one the menu was opened on), or one folder, wait to be pasted.</summary>
    public ScreenCommand<IReadOnlyList<ProductTreeNode>> CutCommand { get; }

    /// <summary>
    /// Paste on the list: what was cut moves into the folder it was asked on (one of the user's, the folder of the
    /// product it was asked on, or the top of the list), as a drop there does, with the notice bar's Undo.
    /// </summary>
    public ScreenCommand<ProductTreeNode> PasteCommand { get; }

    /// <summary>Esc on the list: what was cut is forgotten, and stays where it is.</summary>
    public ScreenCommand ClearCutCommand { get; }

    /// <summary>
    /// Sets the costing of the products picked in the list (or the one its menu was opened on), but for the markup, to Settings' costing
    /// defaults, once it's confirmed, recording a version of each one it changes (VersionedSaves.ApplyCostingAsync).
    /// </summary>
    public ScreenCommand<IReadOnlyList<Product>> ApplyCostingDefaultsCommand { get; }

    /// <summary>Undo on the list's notice bar: puts the products the last move took back where they were.</summary>
    public ScreenCommand UndoMoveCommand { get; }

    /// <summary>
    /// New Product on a folder of the list, or its empty space: a new product, as New starts one, filed there. Null, from
    /// the list's toolbar, files it in the <see cref="CurrentFolder"/>. Like New, it adds the product's row to the list for
    /// its name to be typed into (TreeNameEdit), and the name typed saves it.
    /// </summary>
    public ScreenCommand<ProductFolderNode?> NewProductInCommand { get; }

    /// <summary>New Composite Product, placed as <see cref="NewProductInCommand"/> places a product.</summary>
    public ScreenCommand<ProductFolderNode?> NewCompositeProductInCommand { get; }

    /// <summary>
    /// Rename on a product of the list: its name becomes a box to type into, in place (TreeNameEdit), and the name typed is
    /// saved at once, like a move (IProductListEditor.RenameAsync).
    /// </summary>
    public ScreenCommand<ProductLeafNode> RenameProductCommand { get; }

    /// <summary>Clone on a product of the list: asks for the new product's name, then clones it as saved, as the Clone tab does.</summary>
    public ScreenCommand<ProductLeafNode> CloneProductCommand { get; }

    /// <summary>Create Variant on a product of the list: asks for the variant's name, then makes it, as the Clone tab does.</summary>
    public ScreenCommand<ProductLeafNode> CreateVariantOfCommand { get; }

    /// <summary>Delete on a product of the list, or on the products picked: asks once, then deletes them all, or none when one can't be.</summary>
    public ScreenCommand<IReadOnlyList<Product>> DeleteProductsCommand { get; }

    /// <summary>Restore on a product in the Deleted folder: puts it back in its folder, and picks it.</summary>
    public ScreenCommand<ProductLeafNode> RestoreProductCommand { get; }

    /// <summary>Delete Permanently on a product in the Deleted folder: asks first, then deletes it for good.</summary>
    public ScreenCommand<ProductLeafNode> DeletePermanentlyCommand { get; }

    /// <summary>
    /// New Folder on the list (<see cref="BeginNewFolder"/>): adds a "New folder" row inside the folder it was asked on,
    /// for its name to be typed into (TreeNameEdit), and the name typed adds the folder there.
    /// </summary>
    public ScreenCommand<ProductFolderNode?> NewFolderCommand { get; }

    /// <summary>Rename on one of the user's folders: its name becomes a box to type into, in place, and the name typed renames it.</summary>
    public ScreenCommand<ProductFolderNode> RenameFolderCommand { get; }

    /// <summary>
    /// Delete on one of the user's folders: asks first, then deletes it, and nothing in it: its products and folders go up
    /// into the folder it was in.
    /// </summary>
    public ScreenCommand<ProductFolderNode> DeleteFolderCommand { get; }

    /// <summary>Expand All: opens every folder in the folder given, or in the list.</summary>
    public ScreenCommand<ProductFolderNode?> ExpandAllCommand { get; }

    /// <summary>Collapse All: closes every folder in the folder given, which stays open itself, or in the list.</summary>
    public ScreenCommand<ProductFolderNode?> CollapseAllCommand { get; }

    /// <summary>Print Folder on the list's folder: its products, as saved, in the Print dialog.</summary>
    public ScreenCommand<ProductFolderNode> PrintFolderCommand { get; }

    /// <summary>
    /// Print, or Print 3 Products, on a product's menu: the products picked in the list (Ctrl or Shift), as saved, on the
    /// Print dialog, in the list's order.
    /// </summary>
    public ScreenCommand<IReadOnlyList<Product>> PrintProductsCommand { get; }

    /// <summary>Print All Products on the list's empty space: every product, as saved, in the Print dialog.</summary>
    public ScreenCommand PrintAllCommand { get; }

    /// <summary>
    /// Input: what the prompt is for, its box's label, the name it starts with, and a line saying more. Output: the name
    /// typed, or null if it was cancelled. The page answers it with a dialog (Prompts). Asked by the list's Clone and
    /// Create Variant; the list names everything else in place (TreeNameEdit).
    /// </summary>
    public Interaction<TextPromptRequest, string?> PromptForName { get; } = new();

    /// <summary>Whether the list shows <paramref name="product"/>: nothing is searched for, or <paramref name="search"/> is in what <paramref name="picks"/> look in.</summary>
    private static bool Matches(Product product, string search, ProductListPicks picks) =>
        search.Length == 0 || picks.Matches(product, search);

    /// <summary>
    /// Files the list's rows again from the screen's folders and products, as the search shows them, and the
    /// Deleted folder's.
    /// </summary>
    public void RefreshTree()
    {
        // The tree drops a row from its selection as the row leaves its folder, which is no pick of the user's: with
        // several picked, the first left would otherwise become SelectedTreeNode, and its product the one picked.
        var search = SearchText.Trim();
        var picks = Filters.Picks;
        CurrentFolder.WhileRefreshing(() =>
        {
            ListSelection.Quietly(() =>
            {
                ProductTree.Refresh(
                    _host.Folders,
                    VisibleProducts,
                    isFiltered: IsListFiltered,
                    [.. _host.DeletedProducts.Where(p => Matches(p, search, picks))]);

                // Nothing a search hides stays picked beside other rows, or Delete and Move to would take it unseen.
                foreach (var hidden in SelectedTreeNodes.OfType<ProductTreeNode>().Where(n => !ProductTree.IsListed(n)).ToList())
                {
                    if (SelectedTreeNodes.Count > 1)
                    {
                        SelectedTreeNodes.Remove(hidden);
                    }
                }
            });

            SyncUnlessElsewhere();
        });
    }

    /// <summary>
    /// The product showing is the one it was, read again (a load, its Save). A folder picked stays picked, the top of the
    /// list too, and so does a deleted product, which the form never shows. Otherwise the row goes back to the product
    /// showing: one moved to another folder leaves the tree's selection as it goes, and one a filter hid gets its row back
    /// when the filter ends.
    /// </summary>
    public void SyncUnlessElsewhere()
    {
        if (SelectedTreeNode is not (ProductFolderNode or ProductLeafNode { IsDeleted: true }))
        {
            SyncTreeSelection();
        }
    }

    /// <summary>
    /// The list went to another folder, or its folders were read again. A new product nothing is typed in yet goes along,
    /// as it goes where the list is; one started stays where it was, and so does one whose row is still being named.
    /// </summary>
    private void CurrentFolderChanged()
    {
        if (_host is { SelectedProduct: null, IsDirty: false, NewProductPlace: { } place } && ProductTree.PendingProduct is null)
        {
            place.StartNew(CurrentFolder.FolderId);
        }

        RaisePropertyChanged(nameof(CurrentFolder));
    }

    /// <summary>Shows every product again: the search cleared, whatever it looks in. For a row the list has to show.</summary>
    public void ClearListFilters()
    {
        SearchText = string.Empty;
    }

    protected override object? ShowingRow => _host.SelectedProduct is { } product ? ProductTree.Find(product.Id) : ProductTree.PendingProduct;

    protected override string PickedRecordsProperty => nameof(SelectedTreeProducts);

    // A product's row picks it. A deleted product's row is picked as a folder's is, leaving the form as it is: it's there to
    // restore. So is the new product's, which is the form's already.
    protected override void PickRowFromList(object row)
    {
        if (row is ProductLeafNode { IsDeleted: false, IsNew: false } leaf && leaf.Product.Id != _host.SelectedProduct?.Id)
        {
            _host.Pick(leaf.Product);
        }
    }

    /// <summary>Whether a row picked before a move is still the list's own row, to pick again after it.</summary>
    private bool IsStillListed(object row) => row switch
    {
        ProductLeafNode leaf => ProductTree.Find(leaf.Product.Id) == leaf,
        ProductFolderNode { FolderId: { } id } folder => ProductTree.Folder(id) == folder,
        ProductFolderNode { IsTop: true } => SelectedTreeNodes.Count == 0, // It has no row to be one of several.
        _ => true,
    };

    private async Task MoveAsync(ProductListMove move, bool isUndo)
    {
        // Where each is now, which Undo puts back, and the rows picked, which the tree drops as they move.
        var back = new ProductListMove(
            [.. move.Products.Select(m => _productCache.Lookup(m.ProductId)).Where(p => p.HasValue).Select(p => new ProductMove(p.Value.Id, p.Value.FolderId))],
            [.. _host.Folders.Where(f => move.Folders.Any(m => m.FolderId == f.Id)).Select(f => new ProductFolderMove(f.Id, f.ParentId))]);
        var picked = SelectedTreeNodes.ToList();

        List<int> ids = [.. move.Products.Select(m => m.ProductId)];
        await _editor.MoveAsync(move.Products, move.Folders, _host.SavedVersionsFor(ids), CancellationToken.None);
        await ShowMovedAsync(ids, move.Folders, picked);

        _moveUndo = isUndo ? null : back;
        MoveNotice = isUndo ? null : ProductMoveNotice.For(move, _host.Folders, id => _productCache.Lookup(id) is { HasValue: true } found ? found.Value.Name : null);
    }

    /// <summary>
    /// The products moved, read again and filed in their new folders. A form's selection is only re-pointed at the fresh
    /// copy, as a load re-points it: the form isn't loaded again, so whatever's typed into it stays, and no undo step
    /// changes, since Save never writes a saved product's folder. With nothing typed on a form holding one, the
    /// view loads, so that form has what's saved now, whoever saved it. Of the folders moved only the folders are read, as the
    /// products in them stay as they are. Then the rows the tree dropped from its selection as they moved are picked again.
    /// </summary>
    private async Task ShowMovedAsync(List<int> productIds, IReadOnlyList<ProductFolderMove> folders, IReadOnlyList<object> picked)
    {
        var moved = productIds.Count > 0 ? await _queries.ReadManyAsync(productIds, CancellationToken.None) : [];
        if (folders.Count > 0)
        {
            _host.Folders = await _queries.ReadFoldersAsync(CancellationToken.None);
        }

        _host.ApplyRefresh(() =>
        {
            _productCache.AddOrUpdate(moved.Where(p => !p.IsDeleted));
            RefreshTree();
            _host.ShowMoved(moved);
        });

        foreach (var parent in folders.Select(f => ProductTree.Folder(f.FolderId)?.ParentFolder).OfType<ProductFolderNode>())
        {
            ProductTree.OpenDownTo(parent);
        }

        if (_host.ShowsUnchanged(productIds))
        {
            await _host.LoadAsync();
        }

        ListSelection.Restore(picked, IsStillListed);
    }

    /// <summary>Undo on the notice bar: puts back what the last move took, each where it was.</summary>
    private async Task UndoMoveAsync()
    {
        if (_moveUndo is { } back)
        {
            await MoveAsync(back, isUndo: true);
        }
    }

    /// <summary>
    /// The menu a right-click opens on the list (ProductsListCard): on <paramref name="node"/>'s row, which the list picks
    /// first (keeping the rows picked with it, when it was one of them), or on the list's empty space when it's null. A
    /// product's or a folder's menu covers every row picked with it (<see cref="PickedWith"/>).
    /// </summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(ProductTreeNode? node) => node switch
    {
        ProductLeafNode { IsDeleted: true } leaf => DeletedProductMenu(leaf),
        ProductFolderNode { IsDeletedFolder: true } or ProductFolderNode { IsNewFolder: true } or ProductLeafNode { IsNew: true } => [],
        null or ProductFolderNode { IsTop: true } => EmptySpaceMenu(),
        _ when PickedWith(node) is { Count: > 1 } several && several.Any(n => n is ProductFolderNode) => MoveItems(several, node, $"{several.Count} Items "),
        ProductFolderNode folder => FolderMenu(folder),
        _ => ProductsMenu([.. PickedWith(node).Cast<ProductLeafNode>()]),
    };

    /// <summary>The products and folders picked that can be moved, with <paramref name="node"/> among them, or it alone when it isn't picked.</summary>
    private List<ProductTreeNode> PickedWith(ProductTreeNode node) =>
        SelectedTreeNodes.OfType<ProductTreeNode>().Where(n => CanDrag([n])).ToList() is var picked && picked.Contains(node) ? picked : [node];

    /// <summary>
    /// The item a key runs with the row picked, as that row's menu shows the key beside it: F2 with one row picked alone;
    /// Ctrl+X and Ctrl+V with the first row picked, whose menu covers every one picked with it, as in a file explorer, and so
    /// Del, with several products and nothing else; Esc forgets what was cut. Null when there's nothing to run.
    /// </summary>
    public TreeMenuItem? TreeShortcut(string gesture) => gesture switch
    {
        "Esc" => CutNodes.Count > 0 ? new TreeMenuItem("Cancel Cut", ClearCutCommand) : null,
        "Ctrl+X" or "Ctrl+V" => SelectedTreeNodes is [ProductTreeNode first, ..] ? Item(first, gesture) : null,
        "Del" when SelectedTreeNodes is [ProductTreeNode first, _, ..] => CanDrag(SelectedTreeNodes.Cast<ProductTreeNode>()) ? Item(first, gesture) : null,
        _ => SelectedTreeNodes is [ProductTreeNode node] ? Item(node, gesture) : null,
    };

    private TreeMenuItem? Item(ProductTreeNode node, string gesture) =>
        TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled);

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or ProductTreeNode ? TreeMenuFor(node as ProductTreeNode) : [];

    /// <summary>
    /// What can be dragged, in any number together: products, and the user's folders, with all they hold. The Deleted folder
    /// is fixed, and a deleted product only comes back by Restore.
    /// </summary>
    public static bool CanDrag(IEnumerable<ProductTreeNode> nodes) =>
        nodes.All(node => node is ProductFolderNode { IsUserFolder: true } or ProductLeafNode { IsDeleted: false, IsNew: false });

    // A row a drag starts on is dragged with the rows picked, as a file explorer does: those it allows are what's dropped.
    bool IListTreeScreen.CanDrag(object node) => node is ProductTreeNode row && CanDrag([row]);

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => DropFor(nodes, target) is not null;

    async Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target)
    {
        // Paste runs the same drop, so the guard is DropAsync's, the one place for it.
        if (DropFor(nodes, target) is not { } drop || !await DropAsync(drop))
        {
            return null;
        }

        return drop.Products is [var first, ..] ? ProductTree.Find(first.ProductId) : ProductTree.Folder(drop.Folders[0].FolderId);
    }

    /// <summary>What dropping <paramref name="nodes"/> on <paramref name="target"/>, or the empty space (the top), would do.</summary>
    private ProductListMove? DropFor(IEnumerable<object> nodes, object? target) =>
        nodes.ToList() is { } dragging && dragging.All(n => n is ProductTreeNode)
            ? ProductTree.DropFor([.. dragging.Cast<ProductTreeNode>()], target is null ? ProductTree.Top : target as ProductTreeNode)
            : null;

    /// <summary>
    /// Runs what dropping rows of the list does, or a paste. False, having done nothing, while an earlier move is still
    /// saving (IListTreeScreen.DropAsync says why).
    /// </summary>
    private async Task<bool> DropAsync(ProductListMove drop)
    {
        if (IsMoving)
        {
            return false;
        }

        await MoveCommand.ExecuteAsync(drop);
        return true;
    }

    /// <summary>
    /// True while a move of the list's, or its Undo, is still saving or reading the list again, and both are off till it's
    /// done, from a menu, a key, a drop or a paste: each reads the list as it stands and takes the notice's Undo, so a second
    /// started meanwhile would be judged against the list as it was, and the two would take each other's Undo.
    /// </summary>
    private bool IsMoving => MoveCommand.IsRunning || UndoMoveCommand.IsRunning;

    /// <summary>
    /// Move to, Cut and Paste on <paramref name="on"/>'s menu, for <paramref name="nodes"/>, which <paramref name="what"/>
    /// counts ("3 Products ", or nothing for one). Each place moves every one that isn't there already, greyed when none would.
    /// </summary>
    private List<TreeMenuItem> MoveItems(IReadOnlyList<ProductTreeNode> nodes, ProductTreeNode on, string what)
    {
        return
        [
            new($"Move {what}to")
            {
                Icon = AppIcon.Move,
                Items = MoveToMenu.Items(_host.Folders, MoveTo, leaveOut: [.. nodes.OfType<ProductFolderNode>().Select(f => f.FolderId).OfType<int>()]),
            },
            new($"Cut {what}".TrimEnd(), CutCommand, nodes) { Gesture = "Ctrl+X", Icon = AppIcon.Cut },
            PasteItem(on),
        ];

        TreeMenuItem MoveTo(int? folderId)
        {
            var move = ProductTree.DropFor(nodes, folderId is { } id ? ProductTree.Folder(id) : ProductTree.Top);
            return new(string.Empty, MoveCommand, move) { IsEnabled = move is not null };
        }
    }

    private List<TreeMenuItem> ProductsMenu(IReadOnlyList<ProductLeafNode> leaves)
    {
        var products = leaves.Select(l => l.Product).ToList();
        var isOne = products.Count == 1;

        var items = MoveItems(leaves, leaves[0], isOne ? string.Empty : $"{products.Count} Products ");
        items.Add(new($"Apply Costing Defaults{(isOne ? string.Empty : $" to {products.Count} Products")}…", ApplyCostingDefaultsCommand, products) { Icon = AppIcon.Calculate });
        items.Add(new($"Add Tags{(isOne ? string.Empty : $" to {products.Count} Products")}…", _host.AddTagsCommand, products) { Icon = AppIcon.Add });
        items.Add(new($"Remove Tags{(isOne ? string.Empty : $" from {products.Count} Products")}…", _host.RemoveTagsCommand, products) { Icon = AppIcon.Remove });
        items.Add(new($"Print{(isOne ? string.Empty : $" {products.Count} Products")}", PrintProductsCommand, products) { Icon = AppIcon.Print });

        if (isOne)
        {
            var leaf = leaves[0];
            items.AddRange(
            [
                TreeMenuItem.Separator,
                new("Rename", RenameProductCommand, leaf) { Gesture = "F2", Icon = AppIcon.Rename },
                new("Clone…", CloneProductCommand, leaf) { Icon = AppIcon.Copy },
                new("Create Variant…", CreateVariantOfCommand, leaf) { Icon = AppIcon.Link },
            ]);
        }

        items.AddRange(
        [
            TreeMenuItem.Separator,
            new($"Delete{(isOne ? string.Empty : $" {products.Count} Products")}", DeleteProductsCommand, products) { Gesture = "Del", Icon = AppIcon.Delete },
        ]);
        return items;
    }

    /// <summary>
    /// Paste on <paramref name="target"/>'s menu: what was cut moves into it (one of the user's folders, or the top of
    /// the list), or into the folder of the product it is; greyed with nothing cut, or nothing that would move there.
    /// </summary>
    private TreeMenuItem PasteItem(ProductTreeNode target) =>
        new("Paste", PasteCommand, target) { Gesture = "Ctrl+V", Icon = AppIcon.Paste, IsEnabled = PasteFor(target) is not null };

    /// <summary>
    /// What pasting onto <paramref name="target"/> would do: a drop there of what was cut and is still there, a search hiding
    /// it or not, which may have been typed to find the folder.
    /// </summary>
    private ProductListMove? PasteFor(ProductTreeNode target)
    {
        return ProductTree.DropFor([.. CutNodes.Select(StillThere).OfType<ProductTreeNode>()], target);

        // A product a search hid has another row once it shows again, and none meanwhile.
        ProductTreeNode? StillThere(ProductTreeNode cut) => cut is not ProductLeafNode { Product.Id: var id } ? (IsStillListed(cut) ? cut : null)
            : _productCache.Lookup(id) is { HasValue: true } found ? ProductTree.Find(id) ?? new ProductLeafNode(found.Value)
            : null;
    }

    /// <summary>Whether Cut took the row <paramref name="node"/>, or the one its product had before a search hid it: it's faded.</summary>
    public bool IsCut(ProductTreeNode node) =>
        CutNodes.Any(cut => cut == node || (cut is ProductLeafNode was && node is ProductLeafNode now && was.Product.Id == now.Product.Id));

    /// <summary>
    /// Moves what was cut onto <paramref name="target"/>, as a drop there would, and forgets it. Something no longer there
    /// (deleted since, or a folder gone) is left out; nothing that would move leaves the cut as it was.
    /// </summary>
    private async Task PasteAsync(ProductTreeNode target)
    {
        if (PasteFor(target) is not { } drop || IsMoving)
        {
            return;
        }

        CutNodes = [];
        await DropAsync(drop);
    }

    /// <summary>A product in the Deleted folder: it can only come back, or go for good.</summary>
    private List<TreeMenuItem> DeletedProductMenu(ProductLeafNode leaf) =>
    [
        new("Restore", RestoreProductCommand, leaf) { Icon = AppIcon.Undo },
        TreeMenuItem.Separator,
        new("Delete Permanently", DeletePermanentlyCommand, leaf) { Gesture = "Del", Icon = AppIcon.Delete },
    ];

    /// <summary>One of the user's folders.</summary>
    private List<TreeMenuItem> FolderMenu(ProductFolderNode folder) =>
    [
        new("New Product", NewProductInCommand, folder) { Icon = AppIcon.Add },
        new("New Composite Product", NewCompositeProductInCommand, folder) { Icon = AppIcon.Composite },
        new("New Folder", NewFolderCommand, folder) { Icon = AppIcon.NewFolder },
        TreeMenuItem.Separator,
        .. MoveItems([folder], folder, string.Empty),
        new("Print Folder", PrintFolderCommand, folder) { Icon = AppIcon.Print },
        TreeMenuItem.Separator,
        new("Rename", RenameFolderCommand, folder) { Gesture = "F2", Icon = AppIcon.Rename },
        new("Delete", DeleteFolderCommand, folder) { Gesture = "Del", Icon = AppIcon.Delete },
        TreeMenuItem.Separator,
        new("Expand All", ExpandAllCommand, folder),
        new("Collapse All", CollapseAllCommand, folder),
    ];

    private List<TreeMenuItem> EmptySpaceMenu() =>
    [
        new("New Product", NewProductInCommand, ProductTree.Top) { Icon = AppIcon.Add },
        new("New Composite Product", NewCompositeProductInCommand, ProductTree.Top) { Icon = AppIcon.Composite },
        new("New Folder", NewFolderCommand, ProductTree.Top) { Icon = AppIcon.NewFolder },
        TreeMenuItem.Separator,
        PasteItem(ProductTree.Top),
        new("Print All Products", PrintAllCommand) { Icon = AppIcon.Print },
        TreeMenuItem.Separator,
        new("Expand All", ExpandAllCommand),
        new("Collapse All", CollapseAllCommand),
    ];

    /// <summary>The list's Clone and Create Variant: asks for the new product's name first, starting from "… Copy".</summary>
    private async Task MakeFromWithPromptAsync(ProductLeafNode leaf, TextPromptRequest prompt, Func<Product, string, Task> make)
    {
        var name = (await PromptForName.Handle(prompt))?.Trim();
        if (!string.IsNullOrEmpty(name))
        {
            await make(leaf.Product, name);
        }
    }

    /// <summary>
    /// The list's Rename: the product's name becomes a box to type into, in place (TreeNameEdit), and the name typed is
    /// saved at once (<see cref="RenameProductToAsync"/>). A deleted product isn't renamed.
    /// </summary>
    private void BeginRenameProduct(ProductLeafNode leaf)
    {
        if (leaf.IsDeleted || leaf.IsNew)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(leaf, leaf.Product.Name);
    }

    /// <summary>A folder's Rename: its name becomes a box to type into, in place, and the name typed renames it.</summary>
    private void BeginRenameFolder(ProductFolderNode folder)
    {
        if (!folder.IsUserFolder)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(folder, folder.Title, FolderHint);
    }

    /// <summary>
    /// The list's New Folder: a "New folder" row inside <paramref name="from"/>, picked, with its name ready to be typed,
    /// as in a file explorer; the name typed adds the folder (<see cref="RecordList.CommitTreeNameAsync"/>). From the
    /// list's toolbar, it goes in the <see cref="CurrentFolder"/>. The search is cleared first, so the row shows.
    /// </summary>
    private void BeginNewFolder(ProductFolderNode? from) =>
        BeginNewFolderIn(from is null ? CurrentFolder.FolderId : from.FolderId, ProductFolderNode.NewFolderTitle);

    // In the folder, or from the toolbar where the list is: now, as the question's Save may take the list elsewhere.
    private Task NewInPlaceAsync(ProductFolderNode? folder, bool isComposite)
    {
        var folderId = folder is null ? CurrentFolder.FolderId : folder.FolderId;
        return _host.AfterUnsavedChangesAsync(() => NewInList(folderId, isComposite));
    }

    /// <summary>Picks the user's folder <paramref name="folderId"/>, or the top of the list for none or one gone since: the <see cref="CurrentFolder"/>.</summary>
    public void GoTo(int? folderId) => SelectedTreeNode = folderId is { } id && ProductTree.Folder(id) is { } folder ? folder : ProductTree.Top;

    // Nothing new goes in the Deleted folder: the toolbar's New buttons are off while the list is there.
    private bool CanPutIn(ProductFolderNode? folder) => folder is not null || !CurrentFolder.IsDeleted;

    private void BeginNewFolderIn(int? parentId, string text)
    {
        CancelTreeName();
        ClearListFilters();
        ListNaming.Start(ProductTree.BeginNewFolder(parentId), text, FolderHint);
    }

    /// <summary>
    /// New: the screen's new product (<see cref="IProductsListHost.StartNew"/>), in the user's folder <paramref
    /// name="folderId"/>, or at the top of the list for none, and its row there, picked, with its name ready to be typed, as
    /// a new file in a file explorer. The name typed saves it (<see cref="RecordList.CommitTreeNameAsync"/>). The search is
    /// cleared first, so the row shows.
    /// </summary>
    public void NewInList(int? folderId, bool isComposite)
    {
        CancelTreeName();
        ClearListFilters();
        GoTo(folderId);
        _host.StartNew(CurrentFolder.FolderId, isComposite);
        var row = ProductTree.BeginNewProduct(_host.NewProductPlace!.FolderId, _host.IsEditingComposite);
        ListNaming.Start(row, row.Product.Name);
    }

    /// <summary>
    /// Takes the new product's row out of the list (<see cref="NewInList"/>), and the rows picked, and stops the naming in
    /// it. The form is left as it is, but for a blank one a tab shows now, which goes where the list is; the list goes to
    /// one started (<see cref="CurrentFolder.Follow"/>).
    /// </summary>
    public override void EndNewRow()
    {
        ListNaming.EndNewRow(ProductTree.PendingProduct, ProductTree.EndNewProduct);
        CurrentFolder.Follow();
    }

    /// <summary>Whether a row of the list is a new product's or a new folder's, still to be named.</summary>
    protected override bool IsNewRow(object node) => node is ProductLeafNode { IsNew: true } or ProductFolderNode { IsNewFolder: true };

    /// <summary>
    /// What a name typed into the list's box does (<see cref="RecordList.CommitTreeNameAsync"/>), once it's taken for one:
    /// it's saved, at once, as the row's. A product's or a folder's is renamed; a new folder's adds the folder; a new
    /// product's is saved with the form as it is, which is the costing defaults and nothing else, then opened.
    /// </summary>
    protected override async Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text)
    {
        switch (edit.Node)
        {
            case ProductLeafNode { IsNew: true, Product.IsComposite: true } row:
                NameNewComposite(row, name);
                break;

            case ProductLeafNode { IsNew: true } row:
                await _host.SaveNewAsync(name);
                if (ProductTree.PendingProduct == row)
                {
                    ListNaming.Edit = edit with { InitialText = text };
                }

                break;

            case ProductLeafNode leaf:
                await _host.RunSafelyAsync(() => RenameProductToAsync(leaf, name));
                if (_host.ErrorMessage is not null && ProductTree.Find(leaf.Product.Id) is { } stillListed)
                {
                    ListNaming.Edit = edit with { Node = stillListed, InitialText = text };
                }

                break;

            case ProductFolderNode { IsNewFolder: true } folder:
                ListNaming.EndNewRow(folder, ProductTree.EndNewFolder);
                var parentId = folder.ParentFolderId;
                ProductFolder? added = null;
                await _host.RunSafelyAsync(async () =>
                {
                    var adding = new ProductFolder { Name = name, ParentId = parentId };
                    await _editor.AddFolderAsync(adding, CancellationToken.None);
                    await ReloadFoldersAsync();
                    added = adding;
                });
                if (added is not null && ProductTree.Folder(added.Id) is { } saved)
                {
                    SelectedTreeNode = saved;
                }
                else if (_host.ErrorMessage is not null)
                {
                    BeginNewFolderIn(parentId, text);
                }

                break;

            case ProductFolderNode { FolderId: { } folderId }:
                await _host.RunSafelyAsync(async () =>
                {
                    await _editor.RenameFolderAsync(folderId, name, CancellationToken.None);
                    await ReloadFoldersAsync();
                });
                if (_host.ErrorMessage is not null && ProductTree.Folder(folderId) is { } stillThere)
                {
                    ListNaming.Edit = edit with { Node = stillThere, InitialText = text };
                }

                break;
        }
    }

    /// <summary>Reads the folders again, and files the list's rows in them: only the folders change.</summary>
    private async Task ReloadFoldersAsync()
    {
        _host.Folders = await _queries.ReadFoldersAsync(CancellationToken.None);
        _host.ApplyRefresh(RefreshTree);
    }

    /// <summary>
    /// What Esc does to the row named (<see cref="RecordList.CancelTreeName"/>), once its box is closed: a new product's or
    /// folder's row goes, with nothing saved. The form stays on the new product, blank, as New leaves it.
    /// </summary>
    protected override void TreeNameCancelled(object node)
    {
        switch (node)
        {
            case ProductLeafNode { IsNew: true }:
                EndNewRow();
                _host.ClearNewName();
                break;
            case ProductFolderNode { IsNewFolder: true } folder:
                ListNaming.EndNewRow(folder, ProductTree.EndNewFolder);
                break;
        }
    }

    /// <summary>
    /// The name typed into a new composite's row. A composite can't be saved until it holds two products, so the name goes
    /// into the form, as typed there (an undo step, which Save is offered for), and the row keeps it until Save files the
    /// composite, or the form leaves it, unsaved.
    /// </summary>
    private void NameNewComposite(ProductLeafNode row, string name)
    {
        _host.NameNew(name);
        row.Product = new Product
        {
            Name = name,
            FolderId = row.Product.FolderId,
            CategoryId = row.Product.CategoryId,
            IsComposite = true,
        };
        _host.ShowSuccess($"Add {name}'s products, then Save.");
    }

    /// <summary>
    /// Saves <paramref name="name"/> as the product's at once. On the product the form shows, the name box takes it, and the
    /// form's undo steps take it as given: whatever else is typed there stays to be saved, and no undo brings the old name
    /// back for a Save to write (IProductsListHost.RenamedOnForm).
    /// </summary>
    private async Task RenameProductToAsync(ProductLeafNode leaf, string name)
    {
        var product = leaf.Product;
        await _editor.RenameAsync(product.Id, name, _host.SavedVersionsFor([product.Id]), CancellationToken.None);

        // What's named after it follows: its own sub-recipes, as other products' pickers list them.
        await _host.LoadAfterSavingAsync([product.Id]);
        _host.Renamed(product, name);
    }

    /// <summary>
    /// A folder's Delete: once it's confirmed, deletes the folder and nothing in it. Its products (deleted ones too) and
    /// folders go up into the folder it was in, or the top of the list, where the list goes too; a new product started in it
    /// goes there with them.
    /// </summary>
    private Task DeleteFolderAsync(ProductFolderNode folder)
    {
        if (folder.FolderId is not { } id)
        {
            return Task.CompletedTask;
        }

        var parentId = folder.ParentFolderId;
        var products = _productCache.Items.Count(p => p.FolderId == id);
        var folders = _host.Folders.Count(f => f.ParentId == id);
        var into = ProductFolderRules.PathTitle(_host.Folders, parentId);
        var holds = (products, folders) switch
        {
            (0, 0) => "It is empty.",
            _ => $"Its {string.Join(" and ", new[] { Counted(products, "product"), Counted(folders, "folder") }.Where(c => c.Length > 0))} "
                + $"{(products + folders == 1 ? "moves" : "move")} up to {into}.",
        };

        return _host.RunWithConfirmationAsync(
            $"Delete the '{folder.Title}' folder? {holds}",
            async () =>
            {
                await _editor.DeleteFolderAsync(id, CancellationToken.None);
                _host.FolderDeleted(id, parentId);
                await _host.LoadAsync();
                GoTo(parentId);
            });

        static string Counted(int count, string what) => count switch
        {
            0 => string.Empty,
            1 => $"1 {what}",
            _ => $"{count} {what}s",
        };
    }

    public void Dispose()
    {
        // A change still settling when the app closes is written now, rather than lost.
        _closedFoldersWriter.Dispose();
        ProductTree.Dispose();
        _filterChanges.Dispose();
    }
}
