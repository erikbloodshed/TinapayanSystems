using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;

namespace TinapayanSMS.Presentation.Trees;

/// <summary>What a foldered record list asks of its view, on top of what any record view's list asks (IRecordListHost).</summary>
public interface IFolderedListHost<in TRecord> : IRecordListHost
{
    /// <summary>The saved record the form showing holds; null for none, or a new one.</summary>
    int? ShowingRecordId { get; }

    /// <summary>A record picked in the list: its tab, or the preview tab.</summary>
    void Pick(TRecord record);

    /// <summary>A record's row double-clicked: its tab, kept.</summary>
    void KeepOpen(TRecord record);

    /// <summary>New, from the list: a blank record in the preview tab.</summary>
    void StartNew();
}

/// <summary>A choice on a list's or a form's picker: its value and its words.</summary>
public sealed record Choice<T>(T Value, string Text);

/// <summary>
/// A record view's list: the records in folders (<see cref="Tree"/>), filtered by what the list shows and by a search, as
/// TinapayanBMS's Orders list is. A click on a record opens it in the preview tab, a double-click in a tab that stays; New
/// starts one. Nothing is named in place or dragged: a record's name and folder are on its form.
/// </summary>
public abstract class FolderedRecordList<TRecord> : RecordList, IListTreeScreen
    where TRecord : class
{
    private readonly IFolderedListHost<TRecord> _host;
    private readonly Func<TRecord, int> _idOf;
    private readonly string _newLabel;
    private IReadOnlyList<TRecord> _rows = [];

    protected FolderedRecordList(
        IFolderedListHost<TRecord> host, Func<TRecord, int> idOf, Func<TRecord, string> titleOf, Func<TRecord, string?> noteOf, string newLabel)
    {
        _host = host;
        _idOf = idOf;
        _newLabel = newLabel;
        Tree = new RecordTree<TRecord>(idOf, titleOf, noteOf);
        ExpandAllCommand = ScreenCommand.Of(Tree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(Tree.CollapseAll);
        NewCommand = ScreenCommand.Of(host.StartNew);
    }

    /// <summary>Every record, as the last load read them, whatever the list shows.</summary>
    public IReadOnlyList<TRecord> Rows => _rows;

    private IReadOnlyList<TRecord> _visibleRows = [];

    /// <summary>The records the list shows, in its order.</summary>
    public IReadOnlyList<TRecord> VisibleRows
    {
        get => _visibleRows;
        private set => RaiseAndSetIfChanged(ref _visibleRows, value);
    }

    public RecordTree<TRecord> Tree { get; }

    private string _searchText = string.Empty;

    /// <summary>What's typed into the search: the records <see cref="Matches"/> says hold it.</summary>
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

    /// <summary>The records' rows picked in the list.</summary>
    public IReadOnlyList<RecordLeafNode<TRecord>> SelectedRecordNodes => [.. SelectedTreeNodes.OfType<RecordLeafNode<TRecord>>()];

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    public ScreenCommand NewCommand { get; }

    /// <summary>The view's load: the records as read, in the list's order, each keeping its row, so what's picked stays picked.</summary>
    public void TakeRows(IReadOnlyList<TRecord> records)
    {
        _rows = records;
        RefreshTree();
        RaisePropertyChanged(nameof(Rows));
    }

    /// <summary>Shows <paramref name="id"/>'s record, clearing the search and the filter if they hide it. False when it isn't listed.</summary>
    public bool Reveal(int id)
    {
        if (_rows.All(r => _idOf(r) != id))
        {
            return false;
        }

        if (VisibleRows.All(r => _idOf(r) != id))
        {
            _searchText = string.Empty;
            RaisePropertyChanged(nameof(SearchText));
            ShowEverything();
            RefreshTree();
        }

        return true;
    }

    public void KeepOpen(RecordTreeNode node)
    {
        if (node is RecordLeafNode<TRecord> leaf)
        {
            _host.KeepOpen(leaf.Record);
        }
    }

    public IReadOnlyList<TreeMenuItem> TreeMenuFor(RecordTreeNode? node) => node switch
    {
        RecordLeafNode<TRecord> leaf => [new("Open", ScreenCommand.Of(() => KeepOpen(leaf))) { Icon = AppIcon.FolderOpen }],
        null =>
        [
            new(_newLabel, NewCommand) { Icon = AppIcon.Add },
            new("Expand All", ExpandAllCommand) { Icon = AppIcon.ExpandAll },
            new("Collapse All", CollapseAllCommand) { Icon = AppIcon.CollapseAll },
        ],
        _ => [],
    };

    public TreeMenuItem? TreeShortcut(string gesture) => null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or RecordTreeNode ? TreeMenuFor(node as RecordTreeNode) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow()
    {
    }

    protected override object? ShowingRow => _host.ShowingRecordId is { } id ? Tree.Find(id) : null;

    protected override string PickedRecordsProperty => nameof(SelectedRecordNodes);

    protected override void PickRowFromList(object row)
    {
        if (row is RecordLeafNode<TRecord> leaf && leaf.Id != _host.ShowingRecordId)
        {
            _host.Pick(leaf.Record);
        }
    }

    protected override bool IsNewRow(object node) => false;

    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }

    /// <summary>Whether the list's filter shows <paramref name="record"/>.</summary>
    protected abstract bool Shows(TRecord record);

    /// <summary>Whether <paramref name="record"/> holds <paramref name="search"/>, which isn't empty.</summary>
    protected abstract bool Matches(TRecord record, string search);

    /// <summary>The key of the folder <paramref name="record"/> is filed in.</summary>
    protected abstract string FolderOf(TRecord record);

    /// <summary>A folder's title, from its key: the key itself unless the list says otherwise.</summary>
    protected virtual string FolderTitle(string key) => key;

    /// <summary>The list's order of <paramref name="records"/>, folders and all.</summary>
    protected abstract IEnumerable<TRecord> InOrder(IEnumerable<TRecord> records);

    /// <summary>Sets the list's filter to show every record, for one asked for that it hides.</summary>
    protected abstract void ShowEverything();

    /// <summary>The list's filter changed: what shows is worked out again.</summary>
    protected void RefreshTree()
    {
        var search = SearchText.Trim();
        VisibleRows = [.. InOrder(_rows.Where(r => Shows(r) && (search.Length == 0 || Matches(r, search))))];
        ListSelection.Quietly(() => Tree.Refresh(VisibleRows, FolderOf, FolderTitle, isFiltered: search.Length > 0));
        if (SelectedTreeNode is not RecordFolderNode)
        {
            SyncTreeSelection();
        }
    }

    /// <summary>Whether <paramref name="text"/> holds <paramref name="search"/>, ignoring case.</summary>
    protected static bool Holds(string? text, string search) => text?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false;
}
