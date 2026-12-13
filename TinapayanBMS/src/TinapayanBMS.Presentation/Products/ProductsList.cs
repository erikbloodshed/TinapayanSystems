using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.Products;

/// <summary>What the Products list asks of its view (ProductsState) on top of what any record view's list asks.</summary>
public interface IProductsListHost : IRecordListHost
{
    /// <summary>The product the form showing holds; null for no form.</summary>
    ProductRow? SelectedRow { get; }

    void Pick(ProductRow product);

    void KeepOpen(ProductRow product);
}

/// <summary>
/// The Products view's list: TinapayanRMS's production-stage products in a folder for each category (ProductTree), and a
/// search over their names and categories, as the Mixes list is. Nothing is named, moved, added or deleted here: the
/// products are RMS's, and only their rules are TinapayanBMS's.
/// </summary>
public sealed class ProductsList : RecordList, IListTreeScreen, IDisposable
{
    /// <summary>The view state key the Products list's closed folders are kept under.</summary>
    public const string ClosedFoldersKey = "Products.ClosedFolders";

    private readonly IProductsListHost _host;
    private readonly FolderStateWriter _closedFoldersWriter;
    private IReadOnlyList<ProductRow> _rows = [];

    internal ProductsList(IProductsListHost host, IViewStateStore viewStateStore)
    {
        _host = host;
        Tree = new ProductTree(FolderMemory.Read(viewStateStore, ClosedFoldersKey));
        _closedFoldersWriter = new FolderStateWriter(viewStateStore, ClosedFoldersKey, Tree.ExpansionChanged, Tree.ClosedFolderKeys);
        ExpandAllCommand = ScreenCommand.Of(Tree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(Tree.CollapseAll);
    }

    /// <summary>Every product, by name, whatever the search shows.</summary>
    public IReadOnlyList<ProductRow> Rows => _rows;

    private IReadOnlyList<ProductRow> _visibleRows = [];

    public IReadOnlyList<ProductRow> VisibleRows
    {
        get => _visibleRows;
        private set => RaiseAndSetIfChanged(ref _visibleRows, value);
    }

    public ProductTree Tree { get; }

    private string _searchText = string.Empty;

    /// <summary>What's typed into the list's search: the products whose name or category holds it show, ignoring case.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value ?? string.Empty))
            {
                RefreshTree();
            }
        }
    }

    public IReadOnlyList<ProductLeafNode> SelectedProductNodes => [.. SelectedTreeNodes.OfType<ProductLeafNode>()];

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    public void TakeRows(IReadOnlyList<ProductRow> products)
    {
        _rows = products;
        RefreshTree();
        RaisePropertyChanged(nameof(Rows));
    }

    public void KeepOpen(ProductTreeNode node)
    {
        if (node is ProductLeafNode leaf)
        {
            _host.KeepOpen(leaf.Row);
        }
    }

    public IReadOnlyList<TreeMenuItem> TreeMenuFor(ProductTreeNode? node) => node switch
    {
        ProductLeafNode leaf => [new("Open", ScreenCommand.Of(() => KeepOpen(leaf))) { Icon = AppIcon.FolderOpen }],
        null =>
        [
            new("Expand All", ExpandAllCommand) { Icon = AppIcon.ExpandAll },
            new("Collapse All", CollapseAllCommand) { Icon = AppIcon.CollapseAll },
        ],
        _ => [],
    };

    public TreeMenuItem? TreeShortcut(string gesture) => null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or ProductTreeNode ? TreeMenuFor(node as ProductTreeNode) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.SelectedRow is { } product ? Tree.Find(product.Id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedProductNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is ProductLeafNode leaf && leaf.Row.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(leaf.Row);
        }
    }

    protected override bool IsNewRow(object node) => false;

    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }

    private void RefreshTree()
    {
        var search = SearchText.Trim();
        VisibleRows = search.Length == 0
            ? _rows
            : [.. _rows.Where(p => p.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || p.Category.Contains(search, StringComparison.CurrentCultureIgnoreCase))];
        ListSelection.Quietly(() => Tree.Refresh(_rows, VisibleRows, isFiltered: search.Length > 0));
        if (SelectedTreeNode is not ProductFolderNode)
        {
            SyncTreeSelection();
        }
    }

    public void Dispose()
    {
        _closedFoldersWriter.Dispose();
        Tree.Dispose();
    }
}
