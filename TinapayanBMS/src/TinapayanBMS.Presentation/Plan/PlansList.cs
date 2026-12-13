using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.Plan;

/// <summary>What the Plan view's list asks of its view (PlanState) on top of what any record view's list asks.</summary>
public interface IPlansListHost : IRecordListHost
{
    /// <summary>The saved plan the form showing holds; null for a new one, or no form.</summary>
    SavedPlan? SelectedRow { get; }

    /// <summary>A plan picked in the list: its tab, or the preview tab.</summary>
    void Pick(SavedPlan plan);

    /// <summary>A plan's row double-clicked: its tab, kept.</summary>
    void KeepOpen(SavedPlan plan);

    /// <summary>New, from the list: a new plan in a tab of its own.</summary>
    void StartNew();

    /// <summary>Deletes a plan from its row's menu or Del, once it's confirmed.</summary>
    Task DeleteAsync(SavedPlan plan);
}

/// <summary>A row of the Plan view's list: a saved plan.</summary>
public sealed class PlanNode(SavedPlan plan) : ListTreeNode
{
    private SavedPlan _plan = plan;

    /// <summary>The plan the row stands for, its fresh copy after a load.</summary>
    public SavedPlan Plan
    {
        get => _plan;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _plan, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(DayText));
            }
        }
    }

    public override string Title => Plan.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"Sat 7 Nov", the day it's made, after its name; empty for a plan for any day.</summary>
    public string DayText => Plan.MakeOn?.ToString("ddd d MMM", CultureInfo.CurrentCulture) ?? string.Empty;
}

/// <summary>
/// The Plan view's list: the saved plans, the newest saved first, flat. A click on a plan opens it in the preview tab, a
/// double-click in a tab that stays; Del deletes it, after asking. A plan is named and renamed on its form, where its
/// name is saved with it.
/// </summary>
public sealed class PlansList : RecordList, IListTreeScreen
{
    private readonly IPlansListHost _host;
    private readonly TreeLeaves<SavedPlan, PlanNode> _leaves = new(p => p.Id, p => new PlanNode(p), (node, p) => node.Plan = p);
    private IReadOnlyList<SavedPlan> _rows = [];

    internal PlansList(IPlansListHost host)
    {
        _host = host;
        NewPlanCommand = ScreenCommand.Of(host.StartNew);
        DeletePlanCommand = new ScreenCommand<PlanNode>(node => _host.DeleteAsync(node.Plan));
    }

    /// <summary>The saved plans, the newest saved first, as the last load read them.</summary>
    public IReadOnlyList<SavedPlan> Rows => _rows;

    public ObservableCollection<PlanNode> Nodes { get; } = [];

    /// <summary>The plans picked in the list.</summary>
    public IReadOnlyList<PlanNode> SelectedPlanNodes => [.. SelectedTreeNodes.OfType<PlanNode>()];

    public ScreenCommand NewPlanCommand { get; }

    public ScreenCommand<PlanNode> DeletePlanCommand { get; }

    /// <summary>The view's load: the plans as read, each keeping its row, so what's picked stays picked.</summary>
    public void TakeRows(IReadOnlyList<SavedPlan> plans)
    {
        _rows = plans;
        var picked = SelectedTreeNodes.ToList();
        _leaves.Merge(plans);
        ListSelection.Quietly(() =>
        {
            Nodes.MergeFrom([.. _leaves.RowsOf(plans)], node => node);
            foreach (var gone in SelectedTreeNodes.Where(node => !Nodes.Contains(node)).ToList())
            {
                SelectedTreeNodes.Remove(gone);
            }
        });
        ListSelection.Restore(picked, node => Nodes.Contains(node));
        RaisePropertyChanged(nameof(Rows));
    }

    /// <summary>A row double-clicked: a plan's shows in a tab that stays.</summary>
    public void KeepOpen(PlanNode node) => _host.KeepOpen(node.Plan);

    /// <summary>The menu a right-click opens: on a plan's row, or on the list's empty space (null).</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(PlanNode? node) => node switch
    {
        { } plan =>
        [
            new("Open", ScreenCommand.Of(() => KeepOpen(plan))) { Icon = AppIcon.FolderOpen },
            TreeMenuItem.Separator,
            new("Delete", DeletePlanCommand, plan) { Gesture = "Del", Icon = AppIcon.Delete },
        ],
        null => [new("New Plan", NewPlanCommand) { Icon = AppIcon.Add }],
    };

    /// <summary>The item a key runs with the one row picked (Del); null otherwise.</summary>
    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [PlanNode node]
            ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled)
            : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or PlanNode ? TreeMenuFor(node as PlanNode) : [];

    // Nothing is dragged: the list is in the order the plans were saved.
    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.SelectedRow is { } plan ? _leaves.Find(plan.Id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedPlanNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is PlanNode node && node.Plan.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(node.Plan);
        }
    }

    protected override bool IsNewRow(object node) => false;

    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }
}
