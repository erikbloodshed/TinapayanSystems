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
    private const string FolderHint = "Folder name (isn't a category)";

    private readonly IProductsListHost _host;
    private readonly SourceCache<Product, int> _productCache;
    private readonly ReadOnlyObservableCollection<Product> _visibleProducts;
    private readonly IProductQueries _queries;
    private readonly IProductListEditor _editor;
    private readonly FolderStateWriter _closedFoldersWriter;

    /// <summary>Where what the last move took was before it: what Undo on the notice puts back. Null with nothing to undo.</summary>
    private MoveUndo? _moveUndo;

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

        // The list's commands, each run on the folder or product its menu was opened on (TreeMenuFor). The moves and their
        // Undo run one at a time, whichever kind (IsMoving).
        MoveProductsCommand = new ScreenCommand<IReadOnlyList<ProductMove>>(
            moves => host.RunSafelyAsync(() => MoveProductsAsync(moves, isUndo: false)), _ => !IsMoving);
        MoveFolderCommand = new ScreenCommand<ProductFolderMove>(move => host.RunSafelyAsync(() => MoveFolderAsync(move, isUndo: false)), _ => !IsMoving);
        CutCommand = ScreenCommand.Of<IReadOnlyList<ProductTreeNode>>(nodes => CutNodes = CanDrag(nodes) && nodes.Count > 0 ? [.. nodes] : []);
        PasteCommand = new ScreenCommand<ProductTreeNode>(PasteAsync);
        ClearCutCommand = ScreenCommand.Of(() => CutNodes = []);
        ApplyCostingDefaultsCommand = new ScreenCommand<IReadOnlyList<Product>>(host.ApplyCostingDefaultsAsync);
        UndoMoveCommand = new ScreenCommand(() => host.RunSafelyAsync(UndoMoveAsync), () => MoveNotice is not null && !IsMoving);

        // A new product replaces the one showing, so its unsaved changes are asked about first.
        NewProductInCommand = new ScreenCommand<ProductFolderNode?>(folder => host.AfterUnsavedChangesAsync(
            () => NewInPlace(folder, isComposite: false)));
        NewCompositeProductInCommand = new ScreenCommand<ProductFolderNode?>(folder => host.AfterUnsavedChangesAsync(
            () => NewInPlace(folder, isComposite: true)));
        RenameProductCommand = ScreenCommand.Of<ProductLeafNode>(BeginRenameProduct);
        CloneProductCommand = new ScreenCommand<ProductLeafNode>(leaf => MakeFromWithPromptAsync(
            leaf,
            new TextPromptRequest("Clone Product", "Name", $"{leaf.Product.Name} Copy", $"Copy of {leaf.Product.Name} as last saved."),
            host.CloneAsync));
        CreateVariantOfCommand = new ScreenCommand<ProductLeafNode>(leaf => MakeFromWithPromptAsync(
            leaf,
            new TextPromptRequest("Create Variant", "Name", $"{leaf.Product.Name} Copy", $"Links {leaf.Product.Name}'s recipe, without its packaging."),
            host.CreateVariantAsync));
        DeleteProductCommand = new ScreenCommand<ProductLeafNode>(leaf => host.DeleteAsync(leaf.Product));
        RestoreProductCommand = new ScreenCommand<ProductLeafNode>(leaf => host.RestoreAsync(leaf.Product));
        DeletePermanentlyCommand = new ScreenCommand<ProductLeafNode>(leaf => host.DeletePermanentlyAsync(leaf.Product));
        NewFolderCommand = ScreenCommand.Of<ProductFolderNode?>(BeginNewFolder);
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
    /// The rows Cut (Ctrl+X) took, as in a file explorer: products, or one folder of the user's, faded in the list until
    /// Paste (Ctrl+V) moves them, Esc forgets them, or another Cut takes their place. Nothing is saved until the paste.
    /// </summary>
    public IReadOnlyList<ProductTreeNode> CutNodes
    {
        get => _cutNodes;
        private set => RaiseAndSetIfChanged(ref _cutNodes, value);
    }

    /// <summary>
    /// Products moved to other folders of the Products list (ProductsListCard), by a drag or Move to: files each in its
    /// folder straight away, with no Save, and says so on the list's notice bar with an Undo (MoveNotice). Its
    /// category stays as it is. The form's Save never writes a saved product's folder, so whatever is typed into
    /// the form stays as it is.
    /// </summary>
    public ScreenCommand<IReadOnlyList<ProductMove>> MoveProductsCommand { get; }

    /// <summary>
    /// A folder of the user's dragged, or moved by its Move to: puts it, with all it holds, in another folder or at the top
    /// of the list, straight away (IProductListEditor.MoveFolderAsync), with the notice bar's Undo.
    /// </summary>
    public ScreenCommand<ProductFolderMove> MoveFolderCommand { get; }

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
    /// Sets the costing of the products picked in the list (or the one its menu was opened on) to Settings' costing
    /// defaults, once it's confirmed, recording a version of each one it changes (VersionedSaves.ApplyCostingAsync).
    /// </summary>
    public ScreenCommand<IReadOnlyList<Product>> ApplyCostingDefaultsCommand { get; }

    /// <summary>Undo on the list's notice bar: puts the products the last move took back where they were.</summary>
    public ScreenCommand UndoMoveCommand { get; }

    /// <summary>
    /// New Product Here on a folder of the list: a new product, as New starts one, filed in that folder. Null, from the
    /// list's toolbar or empty space, files it where the row picked is (<see cref="NewProductPlace.Of"/>). Like New, it adds
    /// the product's row to the list for its name to be typed into (TreeNameEdit), and the name typed saves it.
    /// </summary>
    public ScreenCommand<ProductFolderNode?> NewProductInCommand { get; }

    /// <summary>New Composite Product Here on a folder of the list, and New Composite Product from its toolbar or empty space, placed as <see cref="NewProductInCommand"/> places a product.</summary>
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

    /// <summary>Delete on a product of the list: Delete for that product, asking first.</summary>
    public ScreenCommand<ProductLeafNode> DeleteProductCommand { get; }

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
        ListSelection.Quietly(() => ProductTree.Refresh(
            _host.Folders,
            VisibleProducts,
            isFiltered: IsListFiltered,
            [.. _host.DeletedProducts.Where(p => Matches(p, search, picks))]));

        // A folder picked stays picked, and so does a deleted product, which the form never shows. Otherwise the row goes
        // back to the product picked: a product moved to another folder leaves the tree's selection as it goes, and one a
        // filter hid gets its row back when the filter ends.
        if (SelectedTreeNode is not (ProductFolderNode or ProductLeafNode { IsDeleted: true }))
        {
            SyncTreeSelection();
        }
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
        _ => true,
    };

    private async Task MoveProductsAsync(IReadOnlyList<ProductMove> moves, bool isUndo)
    {
        if (moves.Count == 0)
        {
            return;
        }

        // Where each is now, which Undo puts back, and the rows picked, which the tree drops as they move.
        var undo = moves
            .Select(m => _productCache.Lookup(m.ProductId))
            .Where(found => found.HasValue)
            .Select(found => new ProductMove(found.Value.Id, found.Value.FolderId))
            .ToList();
        var picked = SelectedTreeNodes.ToList();

        List<int> ids = [.. moves.Select(m => m.ProductId)];
        await _editor.MoveAsync(moves, _host.SavedVersionsFor(ids), CancellationToken.None);
        await ShowMovedAsync(ids, picked);

        _moveUndo = isUndo ? null : new MoveUndo.Products(undo);
        MoveNotice = isUndo ? null : MoveNoticeFor(moves);
    }

    /// <summary>
    /// The products moved, read again and filed in their new folders. A form's selection is only re-pointed at the fresh
    /// copy, as a load re-points it: the form isn't loaded again, so whatever's typed into it stays, and no undo step
    /// changes, since Save never writes a saved product's folder. With nothing typed on a form holding one, the
    /// view loads, so that form has what's saved now, whoever saved it. Then the rows the tree dropped from its selection as
    /// they moved are picked again.
    /// </summary>
    private async Task ShowMovedAsync(IReadOnlyCollection<int> productIds, IReadOnlyList<object> picked)
    {
        var moved = await _queries.ReadManyAsync(productIds, CancellationToken.None);
        _host.ApplyRefresh(() =>
        {
            _productCache.AddOrUpdate(moved.Where(p => !p.IsDeleted));
            RefreshTree();
            _host.ShowMoved(moved);
        });

        if (_host.ShowsUnchanged(productIds))
        {
            await _host.LoadAsync();
        }

        ListSelection.Restore(picked, IsStillListed);
    }

    /// <summary>
    /// A folder of the user's put somewhere else, with all it holds: only the folders are read again, as the products in it
    /// stay as they are. Its row keeps its place among the rows picked.
    /// </summary>
    private async Task MoveFolderAsync(ProductFolderMove move, bool isUndo)
    {
        if (_host.Folders.FirstOrDefault(f => f.Id == move.FolderId) is not { } folder)
        {
            return;
        }

        var back = new ProductFolderMove(folder.Id, folder.ParentId);
        var picked = SelectedTreeNodes.ToList();
        await _editor.MoveFolderAsync(move, CancellationToken.None);
        await ReloadFoldersAsync();
        if (ProductTree.Folder(folder.Id) is { ParentFolder: { } parent })
        {
            ProductTree.OpenDownTo(parent);
        }

        ListSelection.Restore(picked, IsStillListed);
        _moveUndo = isUndo ? null : new MoveUndo.Folder(back);
        MoveNotice = isUndo ? null : $"Moved {folder.Name} to {ProductFolderRules.PathTitle(_host.Folders, move.ParentId)}";
    }

    /// <summary>
    /// Undo on the notice bar: puts back what the last move took, products to their folders, or a folder where it was.
    /// </summary>
    private async Task UndoMoveAsync()
    {
        switch (_moveUndo)
        {
            case MoveUndo.Products(var back):
                await MoveProductsAsync(back, isUndo: true);
                break;

            case MoveUndo.Folder(var back):
                await MoveFolderAsync(back, isUndo: true);
                break;

            case null:
                break;
        }

        _moveUndo = null;
        MoveNotice = null;
    }

    /// <summary>
    /// What the notice bar says a move did: "Moved Pandesal to Breads › Holiday", "Moved 3 products to Products"
    /// (the top of the list), or "Moved 3 products" (an Undo's, back to several folders).
    /// </summary>
    private string MoveNoticeFor(IReadOnlyList<ProductMove> moves)
    {
        var what = moves.Count == 1 && _productCache.Lookup(moves[0].ProductId) is { HasValue: true } one ? one.Value.Name : $"{moves.Count} products";
        var folderId = moves[0].FolderId;
        return moves.All(m => m.FolderId == folderId)
            ? $"Moved {what} to {ProductFolderRules.PathTitle(_host.Folders, folderId)}"
            : $"Moved {what}";
    }

    /// <summary>
    /// The menu a right-click opens on the list (ProductsListCard): on <paramref name="node"/>'s row, which the list picks
    /// first (keeping the rows picked with it, when it was one of them), or on the list's empty space when it's null. A
    /// product's menu covers every product picked with it.
    /// </summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(ProductTreeNode? node) => node switch
    {
        ProductLeafNode { IsDeleted: true } leaf => DeletedProductMenu(leaf),
        ProductFolderNode { IsDeletedFolder: true } or ProductFolderNode { IsNewFolder: true } or ProductLeafNode { IsNew: true } => [],
        ProductLeafNode leaf => ProductsMenu(SelectedTreeProducts is var picked && picked.Contains(leaf) ? picked : [leaf]),
        ProductFolderNode folder => FolderMenu(folder),
        null => EmptySpaceMenu(),
    };

    /// <summary>
    /// The item a key runs with the row picked, as that row's menu shows the key beside it: F2 and Del with one row picked
    /// alone (with several, a key could take the wrong one); Ctrl+X and Ctrl+V with the first row picked, whose menu covers
    /// every product picked with it, as in a file explorer; Esc forgets what was cut. Null when there's nothing to run.
    /// </summary>
    public TreeMenuItem? TreeShortcut(string gesture) => gesture switch
    {
        "Esc" => CutNodes.Count > 0 ? new TreeMenuItem("Cancel Cut", ClearCutCommand) : null,
        "Ctrl+X" or "Ctrl+V" => SelectedTreeNodes is [ProductTreeNode first, ..] ? Item(first, gesture) : null,
        _ => SelectedTreeNodes is [ProductTreeNode node] ? Item(node, gesture) : null,
    };

    private TreeMenuItem? Item(ProductTreeNode node, string gesture) =>
        TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled);

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or ProductTreeNode ? TreeMenuFor(node as ProductTreeNode) : [];

    /// <summary>
    /// What can be dragged: products, one or several, or one of the user's folders alone, with all it holds. The Deleted
    /// folder is fixed, and a deleted product only comes back by Restore.
    /// </summary>
    public static bool CanDrag(IEnumerable<ProductTreeNode> nodes) => nodes.ToList() switch
    {
        [ProductFolderNode { IsUserFolder: true }] => true,
        var dragging => dragging.All(node => node is ProductLeafNode { IsDeleted: false, IsNew: false }),
    };

    // A row a drag starts on is dragged with the rows picked, as a file explorer does: those it allows (products, or one
    // folder of the user's alone) are what's dropped, and DropFor refuses a folder with products.
    bool IListTreeScreen.CanDrag(object node) => node is ProductTreeNode row && CanDrag([row]);

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => DropFor(nodes, target) is not null;

    async Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target)
    {
        // Paste runs the same drop, so the guard is DropAsync's, the one place for it.
        if (DropFor(nodes, target) is not { } drop || !await DropAsync(drop))
        {
            return null;
        }

        return drop switch
        {
            TreeDrop.Products(var moves) => ProductTree.Find(moves[0].ProductId),
            TreeDrop.Folder(var move) => ProductTree.Folder(move.FolderId),
            _ => null,
        };
    }

    /// <summary>What dropping <paramref name="nodes"/> on <paramref name="target"/>, or the empty space (the top), would do.</summary>
    private TreeDrop? DropFor(IEnumerable<object> nodes, object? target) =>
        nodes.ToList() is { } dragging && dragging.All(n => n is ProductTreeNode)
            ? ProductTree.DropFor([.. dragging.Cast<ProductTreeNode>()], target is null ? ProductTree.Top : target as ProductTreeNode)
            : null;

    /// <summary>
    /// Runs what dropping rows of the list does, or a paste: the products' moves, or the folder's. False, having done
    /// nothing, while an earlier move is still saving (IListTreeScreen.DropAsync says why).
    /// </summary>
    private async Task<bool> DropAsync(TreeDrop drop)
    {
        if (IsMoving)
        {
            return false;
        }

        switch (drop)
        {
            case TreeDrop.Products(var moves):
                await MoveProductsCommand.ExecuteAsync(moves);
                break;
            case TreeDrop.Folder(var move):
                await MoveFolderCommand.ExecuteAsync(move);
                break;
        }

        return true;
    }

    /// <summary>
    /// True while a move of the list's, of products or a folder, or its Undo, is still saving or reading the list again,
    /// and every one of them is off till it's done, from a menu, a key, a drop or a paste: each reads the list as it
    /// stands and takes the notice's Undo, so a second started meanwhile would be judged against the list as it was, and
    /// the two would take each other's Undo. Each command alone was off only while it ran itself.
    /// </summary>
    private bool IsMoving => MoveProductsCommand.IsRunning || MoveFolderCommand.IsRunning || UndoMoveCommand.IsRunning;

    private List<TreeMenuItem> ProductsMenu(IReadOnlyList<ProductLeafNode> leaves)
    {
        var products = leaves.Select(l => l.Product).ToList();
        var isOne = products.Count == 1;

        List<TreeMenuItem> items = [];
        items.Add(new($"Move {(isOne ? string.Empty : $"{products.Count} Products ")}to")
        {
            Icon = AppIcon.Move,
            Items = MoveToItems(MoveProductsTo),
        });
        items.Add(new($"Cut{(isOne ? string.Empty : $" {products.Count} Products")}", CutCommand, (IReadOnlyList<ProductTreeNode>)[.. leaves])
        {
            Gesture = "Ctrl+X",
            Icon = AppIcon.Cut,
        });
        items.Add(PasteItem(leaves[0]));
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
                TreeMenuItem.Separator,
                new("Delete", DeleteProductCommand, leaf) { Gesture = "Del", Icon = AppIcon.Delete },
            ]);
        }

        return items;

        // Each place moving every product picked that isn't in it already, greyed when none would move.
        TreeMenuItem MoveProductsTo(int? folderId)
        {
            var moves = ProductTree.MovesTo(folderId, products);
            return new(string.Empty, MoveProductsCommand, moves) { IsEnabled = moves.Count > 0 };
        }
    }

    /// <summary>
    /// The places in a Move to menu: the top of the list, then the folders there, each holding the folders in it in a submenu
    /// that starts with the folder itself. <paramref name="itemFor"/> makes what moving to a folder (null for the top) runs;
    /// <paramref name="leaveOut"/> is a folder not offered, with every folder in it: the one being moved.
    /// </summary>
    private List<TreeMenuItem> MoveToItems(Func<int?, TreeMenuItem> itemFor, int? leaveOut = null)
    {
        var byParent = _host.Folders.Where(f => f.Id != leaveOut).ToLookup(f => f.ParentId);
        List<TreeMenuItem> items = [itemFor(null) with { Header = ProductFolderRules.TopTitle }];
        if (FolderItems(null) is { Count: > 0 } top)
        {
            items.Add(TreeMenuItem.Separator);
            items.AddRange(top);
        }

        return items;

        // A folder with none in it is an item; one with folders in it a submenu. Only those reached from the top of the
        // list are offered, so a loop of folders left by an edit outside the app is never walked.
        List<TreeMenuItem> FolderItems(int? parentId) =>
        [
            .. byParent[parentId]
                .OrderBy(f => f.Name, StringComparer.CurrentCulture)
                .Select(f =>
                {
                    var item = itemFor(f.Id) with { Header = f.Name };
                    var inside = FolderItems(f.Id);
                    return inside.Count == 0
                        ? item
                        : new TreeMenuItem(f.Name) { Items = [item, TreeMenuItem.Separator, .. inside], IsEnabled = item.IsEnabled || inside.Any(i => i.IsEnabled) };
                }),
        ];
    }

    /// <summary>
    /// Paste on <paramref name="target"/>'s menu: what was cut moves into it (one of the user's folders, or the top of
    /// the list), or into the folder of the product it is; greyed with nothing cut, or nothing that would move there.
    /// </summary>
    private TreeMenuItem PasteItem(ProductTreeNode target) =>
        new("Paste", PasteCommand, target) { Gesture = "Ctrl+V", Icon = AppIcon.Paste, IsEnabled = PasteFor(target) is not null };

    /// <summary>What pasting onto <paramref name="target"/> would do: a drop there of what was cut and is still listed.</summary>
    private TreeDrop? PasteFor(ProductTreeNode target) =>
        CutNodes.Where(IsStillListed).ToList() is { Count: > 0 } cut ? ProductTree.DropFor(cut, target) : null;

    /// <summary>
    /// Moves what was cut onto <paramref name="target"/>, as a drop there would, and forgets it. Something no longer listed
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
    private List<TreeMenuItem> FolderMenu(ProductFolderNode folder)
    {
        List<TreeMenuItem> items =
        [
            new("New Product Here", NewProductInCommand, folder) { Icon = AppIcon.Add },
            new("New Composite Product Here", NewCompositeProductInCommand, folder) { Icon = AppIcon.Composite },
            new("New Folder", NewFolderCommand, folder) { Icon = AppIcon.NewFolder },
            TreeMenuItem.Separator,
        ];

        var folderId = folder.FolderId!.Value;
        items.AddRange(
        [
            new("Move to")
            {
                Icon = AppIcon.Move,
                Items = MoveToItems(
                    parentId => new(string.Empty, MoveFolderCommand, new ProductFolderMove(folderId, parentId)) { IsEnabled = parentId != folder.ParentFolderId },
                    leaveOut: folderId),
            },
            new("Cut", CutCommand, (IReadOnlyList<ProductTreeNode>)[folder]) { Gesture = "Ctrl+X", Icon = AppIcon.Cut },
            PasteItem(folder),
            new("Print Folder", PrintFolderCommand, folder) { Icon = AppIcon.Print },
            TreeMenuItem.Separator,
            new("Rename", RenameFolderCommand, folder) { Gesture = "F2", Icon = AppIcon.Rename },
            new("Delete", DeleteFolderCommand, folder) { Gesture = "Del", Icon = AppIcon.Delete },
            TreeMenuItem.Separator,
            new("Expand All", ExpandAllCommand, folder),
            new("Collapse All", CollapseAllCommand, folder),
        ]);
        return items;
    }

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
    /// list's empty space it goes at the top of the list; from its toolbar, in the folder picked, or the folder of the
    /// product picked, or at the top. The search is cleared first, so the row shows.
    /// </summary>
    private void BeginNewFolder(ProductFolderNode? from) =>
        BeginNewFolderIn(NewProductPlace.Of(from ?? SelectedTreeNode), ProductFolderNode.NewFolderTitle);

    // New Product (Here) and New Composite Product (Here): in the folder, or with none, where the row picked is.
    private void NewInPlace(ProductFolderNode? folder, bool isComposite) =>
        NewInList(NewProductPlace.Of(folder ?? SelectedTreeNode), isComposite);

    private void BeginNewFolderIn(int? parentId, string text)
    {
        CancelTreeName();
        ClearListFilters();
        ListNaming.Start(ProductTree.BeginNewFolder(parentId), text, FolderHint);
    }

    /// <summary>
    /// New and New Product Here: the screen's new product (<see cref="IProductsListHost.StartNew"/>), and its row in the
    /// list, in the folder Save would file it in, picked, with its name ready to be typed, as a new file in a file explorer.
    /// The name typed saves it (<see cref="RecordList.CommitTreeNameAsync"/>). The search is cleared
    /// first, so the row shows.
    /// </summary>
    public void NewInList(int? folderId = null, bool isComposite = false)
    {
        CancelTreeName();
        ClearListFilters();
        _host.StartNew(folderId, isComposite);
        var row = ProductTree.BeginNewProduct(_host.NewProductPlace!.FolderId, _host.IsEditingComposite);
        ListNaming.Start(row, row.Product.Name);
    }

    /// <summary>
    /// Takes the new product's row out of the list (<see cref="NewInList"/>), and the rows picked, and stops the naming in
    /// it. The form is left as it is.
    /// </summary>
    public override void EndNewRow() => ListNaming.EndNewRow(ProductTree.PendingProduct, ProductTree.EndNewProduct);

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
    /// folders go up into the folder it was in, or the top of the list; a new product started in it goes there with them.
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
            (0, 0) => "It's empty.",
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
