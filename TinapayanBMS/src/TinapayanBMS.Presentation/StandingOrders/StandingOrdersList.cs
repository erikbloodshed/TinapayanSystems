using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.StandingOrders;

/// <summary>What the Standing Orders list asks of its view on top of what any record view's list asks.</summary>
public interface IStandingOrdersListHost : IRecordListHost
{
    StandingOrder? SelectedRow { get; }

    void Pick(StandingOrder standing);

    void KeepOpen(StandingOrder standing);

    void StartNew();

    Task DeleteAsync(StandingOrder standing);
}

/// <summary>A standing order on the list: its name, then its days, or Inactive.</summary>
public sealed class StandingOrderNode(StandingOrder standing) : ListTreeNode
{
    private StandingOrder _standing = standing;

    public StandingOrder Standing
    {
        get => _standing;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _standing, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(DaysText));
            }
        }
    }

    public override string Title => Standing.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"Mon, Thu", "Weekdays", or "Inactive".</summary>
    public string DaysText => Standing.IsActive ? StandingOrderRules.Describe(Standing.Days) : "Inactive";
}

/// <summary>
/// The Standing Orders view's list: the stores' standing orders by name, each with its days. A click opens one in the
/// preview tab, a double-click in a tab that stays; Del deletes the picked one, after asking. As the Plan view's list.
/// </summary>
public sealed class StandingOrdersList : RecordList, IListTreeScreen
{
    private readonly IStandingOrdersListHost _host;
    private readonly TreeLeaves<StandingOrder, StandingOrderNode> _leaves = new(s => s.Id, s => new StandingOrderNode(s), (node, s) => node.Standing = s);
    private IReadOnlyList<StandingOrder> _rows = [];

    internal StandingOrdersList(IStandingOrdersListHost host)
    {
        _host = host;
        NewCommand = ScreenCommand.Of(host.StartNew);
        DeleteCommand = new ScreenCommand<StandingOrderNode>(node => _host.DeleteAsync(node.Standing));
    }

    public IReadOnlyList<StandingOrder> Rows => _rows;

    public ObservableCollection<StandingOrderNode> Nodes { get; } = [];

    public IReadOnlyList<StandingOrderNode> SelectedStandingNodes => [.. SelectedTreeNodes.OfType<StandingOrderNode>()];

    public ScreenCommand NewCommand { get; }

    public ScreenCommand<StandingOrderNode> DeleteCommand { get; }

    public void TakeRows(IReadOnlyList<StandingOrder> standings)
    {
        _rows = standings;
        var picked = SelectedTreeNodes.ToList();
        _leaves.Merge(standings);
        ListSelection.Quietly(() =>
        {
            Nodes.MergeFrom([.. _leaves.RowsOf(standings)], node => node);
            foreach (var gone in SelectedTreeNodes.Where(node => !Nodes.Contains(node)).ToList())
            {
                SelectedTreeNodes.Remove(gone);
            }
        });
        ListSelection.Restore(picked, node => Nodes.Contains(node));
        RaisePropertyChanged(nameof(Rows));
    }

    public void KeepOpen(StandingOrderNode node) => _host.KeepOpen(node.Standing);

    public IReadOnlyList<TreeMenuItem> TreeMenuFor(StandingOrderNode? node) => node switch
    {
        { } standing =>
        [
            new("Open", ScreenCommand.Of(() => KeepOpen(standing))) { Icon = AppIcon.FolderOpen },
            TreeMenuItem.Separator,
            new("Delete", DeleteCommand, standing) { Gesture = "Del", Icon = AppIcon.Delete },
        ],
        null => [new("New Standing Order", NewCommand) { Icon = AppIcon.Add }],
    };

    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [StandingOrderNode node]
            ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled)
            : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or StandingOrderNode ? TreeMenuFor(node as StandingOrderNode) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.SelectedRow is { } standing ? _leaves.Find(standing.Id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedStandingNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is StandingOrderNode node && node.Standing.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(node.Standing);
        }
    }

    protected override bool IsNewRow(object node) => false;

    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }
}
