using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.Batches;

/// <summary>What the saved batches list asks of its view on top of what any record view's list asks.</summary>
public interface ISavedBatchesListHost : IRecordListHost
{
    SavedBatch? SelectedRow { get; }

    void Pick(SavedBatch batch);

    void KeepOpen(SavedBatch batch);

    void StartNew();

    Task DeleteAsync(SavedBatch batch);
}

/// <summary>A saved batch on the list: its name, then its mix and how many of it.</summary>
public sealed class SavedBatchNode(SavedBatch batch) : ListTreeNode
{
    private SavedBatch _batch = batch;

    public SavedBatch Batch
    {
        get => _batch;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _batch, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(MixText));
            }
        }
    }

    public override string Title => Batch.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"Sweet Dough × 2": its mix, and how many of its batches one of it is.</summary>
    public string MixText => string.Create(CultureInfo.CurrentCulture, $"{Batch.MixName} × {Batch.Multiplier:0.##}");
}

/// <summary>
/// The saved batches by name, each with its mix and how many of it. A click opens one in the preview tab, a double-click
/// in a tab that stays; Del deletes the picked one, after asking. As the Standing Orders view's list.
/// </summary>
public sealed class SavedBatchesList : RecordList, IListTreeScreen
{
    private readonly ISavedBatchesListHost _host;
    private readonly TreeLeaves<SavedBatch, SavedBatchNode> _leaves = new(s => s.Id, s => new SavedBatchNode(s), (node, s) => node.Batch = s);
    private IReadOnlyList<SavedBatch> _rows = [];

    internal SavedBatchesList(ISavedBatchesListHost host)
    {
        _host = host;
        NewCommand = ScreenCommand.Of(host.StartNew);
        DeleteCommand = new ScreenCommand<SavedBatchNode>(node => _host.DeleteAsync(node.Batch));
    }

    public IReadOnlyList<SavedBatch> Rows => _rows;

    public ObservableCollection<SavedBatchNode> Nodes { get; } = [];

    public IReadOnlyList<SavedBatchNode> SelectedBatchNodes => [.. SelectedTreeNodes.OfType<SavedBatchNode>()];

    public ScreenCommand NewCommand { get; }

    public ScreenCommand<SavedBatchNode> DeleteCommand { get; }

    public void TakeRows(IReadOnlyList<SavedBatch> batches)
    {
        _rows = batches;
        var picked = SelectedTreeNodes.ToList();
        _leaves.Merge(batches);
        ListSelection.Quietly(() =>
        {
            Nodes.MergeFrom([.. _leaves.RowsOf(batches)], node => node);
            foreach (var gone in SelectedTreeNodes.Where(node => !Nodes.Contains(node)).ToList())
            {
                SelectedTreeNodes.Remove(gone);
            }
        });
        ListSelection.Restore(picked, node => Nodes.Contains(node));
        RaisePropertyChanged(nameof(Rows));
    }

    public void KeepOpen(SavedBatchNode node) => _host.KeepOpen(node.Batch);

    public IReadOnlyList<TreeMenuItem> TreeMenuFor(SavedBatchNode? node) => node switch
    {
        { } batch =>
        [
            new("Open", ScreenCommand.Of(() => KeepOpen(batch))) { Icon = AppIcon.FolderOpen },
            TreeMenuItem.Separator,
            new("Delete", DeleteCommand, batch) { Gesture = "Del", Icon = AppIcon.Delete },
        ],
        null => [new("New Saved Batch", NewCommand) { Icon = AppIcon.Add }],
    };

    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [SavedBatchNode node]
            ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled)
            : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or SavedBatchNode ? TreeMenuFor(node as SavedBatchNode) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.SelectedRow is { } batch ? _leaves.Find(batch.Id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedBatchNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is SavedBatchNode node && node.Batch.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(node.Batch);
        }
    }

    protected override bool IsNewRow(object node) => false;

    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }
}
