using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;

namespace TinapayanBMS.Presentation.Orders;

/// <summary>A row of the Orders list's tree: a day's folder, or an order needed that day.</summary>
public abstract class OrderTreeNode : ListTreeNode;

/// <summary>A day's folder in the Orders list: the orders needed (picked up or delivered) that day.</summary>
public sealed class OrderDayNode : OrderTreeNode, ITreeFolder<OrderTreeNode>
{
    internal OrderDayNode(DateOnly day)
    {
        Day = day;
        Children.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(Icon));
    }

    public DateOnly Day { get; }

    public string Key => Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private int _count;

    public override int Count => _count;

    public override string Title => Day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture);

    public override AppIcon? Icon => IsExpanded && Children.Count > 0 ? AppIcon.FolderOpen : AppIcon.Folder;

    public override bool IsFolder => true;

    public ObservableCollection<OrderTreeNode> Children { get; } = [];

    private bool _isExpanded;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            RaiseAndSetIfChanged(ref _isExpanded, value);
            RaisePropertyChanged(nameof(Icon));
        }
    }

    void ITreeFolder<OrderTreeNode>.ShowCount(int count) => RaiseAndSetIfChanged(ref _count, count, nameof(Count));

    void ITreeFolder<OrderTreeNode>.AnnounceExpanded() => RaisePropertyChanged(nameof(IsExpanded));
}

/// <summary>An order in its day's folder: its number, then its store, customer and status after it.</summary>
public sealed class OrderLeafNode(OrderSummary order) : OrderTreeNode
{
    private OrderSummary _order = order;

    public OrderSummary Order
    {
        get => _order;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _order, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(Note));
            }
        }
    }

    public override string Title => Order.OrderNumber;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"Branch 2 · Maria Santos · Accepted".</summary>
    public string Note => string.Join(" · ", new[] { Order.StoreName, Order.CustomerName, OrderText.StatusOf(Order.Status) }.Where(t => !string.IsNullOrEmpty(t)));
}

/// <summary>
/// The Orders list as a tree: a folder for each day orders are needed, soonest first, each holding its orders by time
/// and number. Every folder starts open. A load merges rather than rebuilds, as the Mixes list's tree does.
/// </summary>
public sealed class OrderTree
{
    private readonly TreeLeaves<OrderSummary, OrderLeafNode> _leaves = new(o => o.Id, o => new OrderLeafNode(o), (leaf, o) => leaf.Order = o);
    private readonly Dictionary<DateOnly, OrderDayNode> _folders = [];

    public ObservableCollection<OrderDayNode> Roots { get; } = [];

    public OrderLeafNode? Find(int orderId) => _leaves.Find(orderId);

    public void ExpandAll()
    {
        foreach (var folder in _folders.Values)
        {
            folder.IsExpanded = true;
        }
    }

    public void CollapseAll()
    {
        foreach (var folder in _folders.Values)
        {
            folder.IsExpanded = false;
        }
    }

    /// <summary>Brings the tree in line with <paramref name="shown"/>, the orders the list shows, in their order.</summary>
    public void Refresh(IReadOnlyList<OrderSummary> shown, bool isFiltered)
    {
        var days = shown.Select(o => o.NeededOn).Distinct().Order().ToList();
        _leaves.Merge(shown);
        foreach (var day in days.Where(d => !_folders.ContainsKey(d)))
        {
            _folders[day] = new OrderDayNode(day) { IsExpanded = true };
        }

        foreach (var gone in _folders.Keys.Where(d => !days.Contains(d)).ToList())
        {
            _folders.Remove(gone);
        }

        var byDay = shown.ToLookup(o => o.NeededOn);
        List<(OrderDayNode Folder, List<OrderTreeNode> Rows)> wanted =
            [.. days.Select(d => (_folders[d], (List<OrderTreeNode>)[.. _leaves.RowsOf(byDay[d])]))];
        TreeRows.RemoveLeaving(Roots, wanted, isFiltered);
        TreeRows.LayFolders(Roots, wanted, isFiltered);
    }
}
