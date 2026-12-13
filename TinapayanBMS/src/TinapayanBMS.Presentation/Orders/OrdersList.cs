using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.Orders;

/// <summary>What the Orders list asks of its view (OrdersState) on top of what any record view's list asks.</summary>
public interface IOrdersListHost : IRecordListHost
{
    /// <summary>The order the form showing holds; null for none, or a new one.</summary>
    int? SelectedOrderId { get; }

    void Pick(OrderSummary order);

    void KeepOpen(OrderSummary order);

    void StartNew();
}

/// <summary>Which orders the Orders list shows.</summary>
public enum OrderShow
{
    /// <summary>Those still being checked, and those accepted and not yet released.</summary>
    Current,
    BeingChecked,
    Accepted,

    /// <summary>Not accepted, replaced by a change, or released.</summary>
    Closed,
    All,
}

/// <summary>
/// The Orders view's list: the Order Register's orders in a folder for each day they're needed, soonest first, filtered
/// by Show and by a search over their numbers, stores and customers. A click on an order opens it in the preview tab, a
/// double-click in a tab that stays; New starts one.
/// </summary>
public sealed class OrdersList : RecordList, IListTreeScreen
{
    private readonly IOrdersListHost _host;
    private IReadOnlyList<OrderSummary> _rows = [];

    internal OrdersList(IOrdersListHost host)
    {
        _host = host;
        ExpandAllCommand = ScreenCommand.Of(Tree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(Tree.CollapseAll);
        NewCommand = ScreenCommand.Of(host.StartNew);
    }

    public static IReadOnlyList<OrderChoice<OrderShow>> ShowChoices { get; } =
    [
        new(OrderShow.Current, "Current"),
        new(OrderShow.BeingChecked, "Being checked"),
        new(OrderShow.Accepted, "Accepted"),
        new(OrderShow.Closed, "Closed"),
        new(OrderShow.All, "All"),
    ];

    /// <summary>Every order, as the last load read them, whatever the list shows.</summary>
    public IReadOnlyList<OrderSummary> Rows => _rows;

    private IReadOnlyList<OrderSummary> _visibleRows = [];

    public IReadOnlyList<OrderSummary> VisibleRows
    {
        get => _visibleRows;
        private set => RaiseAndSetIfChanged(ref _visibleRows, value);
    }

    public OrderTree Tree { get; } = new();

    private OrderShow _show = OrderShow.Current;

    /// <summary>Which orders show: Current to start with.</summary>
    public OrderShow Show
    {
        get => _show;
        set
        {
            if (RaiseAndSetIfChanged(ref _show, value))
            {
                RefreshTree();
            }
        }
    }

    private string _searchText = string.Empty;

    /// <summary>What's typed into the search: the orders whose number, store or customer holds it.</summary>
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

    public IReadOnlyList<OrderLeafNode> SelectedOrderNodes => [.. SelectedTreeNodes.OfType<OrderLeafNode>()];

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    public ScreenCommand NewCommand { get; }

    /// <summary>Whether <paramref name="status"/> is among those <paramref name="show"/> lists.</summary>
    public static bool Shows(OrderShow show, OrderStatus status) => show switch
    {
        OrderShow.Current => status is OrderStatus.Received or OrderStatus.AwaitingAnswer or OrderStatus.Accepted,
        OrderShow.BeingChecked => status is OrderStatus.Received or OrderStatus.AwaitingAnswer,
        OrderShow.Accepted => status == OrderStatus.Accepted,
        OrderShow.Closed => status is OrderStatus.NotAccepted or OrderStatus.Replaced or OrderStatus.Released,
        _ => true,
    };

    public void TakeRows(IReadOnlyList<OrderSummary> orders)
    {
        _rows = orders;
        RefreshTree();
        RaisePropertyChanged(nameof(Rows));
    }

    public void KeepOpen(OrderTreeNode node)
    {
        if (node is OrderLeafNode leaf)
        {
            _host.KeepOpen(leaf.Order);
        }
    }

    public IReadOnlyList<TreeMenuItem> TreeMenuFor(OrderTreeNode? node) => node switch
    {
        OrderLeafNode leaf => [new("Open", ScreenCommand.Of(() => KeepOpen(leaf))) { Icon = AppIcon.FolderOpen }],
        null =>
        [
            new("New Order", NewCommand) { Icon = AppIcon.Add },
            new("Expand All", ExpandAllCommand) { Icon = AppIcon.ExpandAll },
            new("Collapse All", CollapseAllCommand) { Icon = AppIcon.CollapseAll },
        ],
        _ => [],
    };

    public TreeMenuItem? TreeShortcut(string gesture) => null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or OrderTreeNode ? TreeMenuFor(node as OrderTreeNode) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.SelectedOrderId is { } id ? Tree.Find(id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedOrderNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is OrderLeafNode leaf && leaf.Order.Id != _host.SelectedOrderId)
        {
            _host.Pick(leaf.Order);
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
        VisibleRows =
        [
            .. _rows.Where(o => Shows(Show, o.Status) && (search.Length == 0
                || o.OrderNumber.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || o.StoreName.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || (o.CustomerName?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false))),
        ];
        ListSelection.Quietly(() => Tree.Refresh(VisibleRows, isFiltered: search.Length > 0));
        if (SelectedTreeNode is not OrderDayNode)
        {
            SyncTreeSelection();
        }
    }
}
