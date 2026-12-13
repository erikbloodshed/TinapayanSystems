using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.Mixes;

/// <summary>What the Mixes list asks of its view (MixesState) on top of what any record view's list asks (IRecordListHost).</summary>
public interface IMixesListHost : IRecordListHost
{
    /// <summary>The mix the form showing holds; null for no form.</summary>
    RmsMix? SelectedRow { get; }

    /// <summary>A mix picked in the list: its tab, or the preview tab.</summary>
    void Pick(RmsMix mix);

    /// <summary>A mix's row double-clicked: its tab, kept.</summary>
    void KeepOpen(RmsMix mix);
}

/// <summary>
/// The Mixes view's list: TinapayanRMS's mixes in a folder for each role (MixTree), and a search over their names and roles,
/// as the WPF app's Mixes screen searched them. A click on a mix opens it in the preview tab, a double-click in a tab that
/// stays. Nothing is named, moved, added or deleted here: the mixes are changed in RMS. The folders left closed are kept in
/// the view state for next time, as RMS's lists keep theirs.
/// </summary>
public sealed class MixesList : RecordList, IListTreeScreen, IDisposable
{
    /// <summary>The view state key the Mixes list's closed folders are kept under (IViewStateStore).</summary>
    public const string ClosedFoldersKey = "Mixes.ClosedFolders";

    private readonly IMixesListHost _host;
    private readonly FolderStateWriter _closedFoldersWriter;
    private IReadOnlyList<RmsMix> _rows = [];

    internal MixesList(IMixesListHost host, IViewStateStore viewStateStore)
    {
        _host = host;
        Tree = new MixTree(FolderMemory.Read(viewStateStore, ClosedFoldersKey));
        _closedFoldersWriter = new FolderStateWriter(viewStateStore, ClosedFoldersKey, Tree.ExpansionChanged, Tree.ClosedFolderKeys);
        ExpandAllCommand = ScreenCommand.Of(Tree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(Tree.CollapseAll);
    }

    /// <summary>Every mix, by role and then name, as the last load read them, whatever the search shows.</summary>
    public IReadOnlyList<RmsMix> Rows => _rows;

    private IReadOnlyList<RmsMix> _visibleRows = [];

    /// <summary>The mixes the list shows: those whose name or role holds <see cref="SearchText"/>.</summary>
    public IReadOnlyList<RmsMix> VisibleRows
    {
        get => _visibleRows;
        private set => RaiseAndSetIfChanged(ref _visibleRows, value);
    }

    /// <summary>The list's tree (MixesListCard draws it): <see cref="VisibleRows"/> filed in a folder for their role.</summary>
    public MixTree Tree { get; }

    private string _searchText = string.Empty;

    /// <summary>What's typed into the list's search: the mixes whose name or role holds it show, ignoring case.</summary>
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

    /// <summary>The mixes picked in the list.</summary>
    public IReadOnlyList<MixLeafNode> SelectedMixNodes => [.. SelectedTreeNodes.OfType<MixLeafNode>()];

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    /// <summary>The view's load: the mixes as read, each keeping its row, so what's picked stays picked.</summary>
    public void TakeRows(IReadOnlyList<RmsMix> mixes)
    {
        _rows = mixes;
        RefreshTree();
        RaisePropertyChanged(nameof(Rows));
    }

    /// <summary>A row double-clicked: a mix's shows in a tab that stays, as a file double-clicked does in Visual Studio Code.</summary>
    public void KeepOpen(MixTreeNode node)
    {
        if (node is MixLeafNode leaf)
        {
            _host.KeepOpen(leaf.Mix);
        }
    }

    /// <summary>The menu a right-click opens: Open on a mix's row; Expand All and Collapse All on the list's empty space (null).</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(MixTreeNode? node) => node switch
    {
        MixLeafNode leaf => [new("Open", ScreenCommand.Of(() => KeepOpen(leaf))) { Icon = AppIcon.FolderOpen }],
        null =>
        [
            new("Expand All", ExpandAllCommand) { Icon = AppIcon.ExpandAll },
            new("Collapse All", CollapseAllCommand) { Icon = AppIcon.CollapseAll },
        ],
        _ => [],
    };

    /// <summary>No key runs a menu item here: there's nothing to rename or delete.</summary>
    public TreeMenuItem? TreeShortcut(string gesture) => null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or MixTreeNode ? TreeMenuFor(node as MixTreeNode) : [];

    // Nothing is dragged: a mix's role is set in RMS.
    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.SelectedRow is { } mix ? Tree.Find(mix.Id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedMixNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is MixLeafNode leaf && leaf.Mix.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(leaf.Mix);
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
            : [.. _rows.Where(m => m.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || m.Role.Contains(search, StringComparison.CurrentCultureIgnoreCase))];
        // The tree drops a row from its selection as the row leaves its folder, which is no pick of the user's.
        ListSelection.Quietly(() => Tree.Refresh(_rows, VisibleRows, isFiltered: search.Length > 0));
        if (SelectedTreeNode is not MixFolderNode)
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
