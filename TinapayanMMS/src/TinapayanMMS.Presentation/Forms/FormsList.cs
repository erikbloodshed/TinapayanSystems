using System.Collections.ObjectModel;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Presentation.Trees;

namespace TinapayanMMS.Presentation.Forms;

/// <summary>What a list of forms asks of its view, on top of what any record view's list asks.</summary>
public interface IFormsListHost : IRecordListHost
{
    IReadOnlyList<FormListEntry> Entries { get; }

    /// <summary>The saved form the tab showing holds; null for a new one, or none.</summary>
    int? ShowingId { get; }

    void Pick(int id);

    void KeepOpen(int id);

    bool StartNew();

    /// <summary>Deletes a draft, once it's confirmed.</summary>
    Task DeleteAsync(int id);
}

/// <summary>
/// A record view's list of numbered forms (Purchase Orders, Material Transfers, Returns and Stock Control's four;
/// FormsListCard draws it): a table, a row each with its number, status and date, searched by any of them or what it's
/// about, in the order of whichever column was last sorted by, which is remembered between visits; the newest first to start
/// with. A click opens a form in the preview tab, a double-click in a tab of its own. A form isn't renamed or moved: its
/// number and step are its own. A draft can be deleted from its menu.
/// </summary>
public sealed class FormsList : RecordList, IListTreeScreen
{
    private readonly IFormsListHost _host;
    private readonly IViewStateStore _viewState;
    private readonly string _sortKey;
    private readonly string _newTitle;
    private readonly TreeLeaves<FormListEntry, FormListRow> _rows = new(e => e.Id, e => new FormListRow(e), (row, entry) => row.Entry = entry);
    private FormListRow? _pending;

    /// <param name="name">The list's own name, which its order is kept under: "PurchaseOrders".</param>
    /// <param name="newTitle">What a new form's row is called until it's saved: "New order".</param>
    public FormsList(IFormsListHost host, IViewStateStore viewStateStore, string name, string newTitle)
    {
        _host = host;
        _viewState = viewStateStore;
        _sortKey = name + ".Sort";
        _newTitle = newTitle;
        (_sortedBy, _isReversed) = ReadSort();
        NewFormCommand = new ScreenCommand(() => host.AfterUnsavedChangesAsync(NewInList));
        DeleteFormCommand = new ScreenCommand<FormListRow>(row => host.DeleteAsync(row.Entry.Id), row => row.Entry.CanDelete);
        SortByCommand = ScreenCommand.Of<FormsColumn>(SortBy);
        RefreshTree();
    }

    /// <summary>The rows as the table draws them, top to bottom, a new form's first.</summary>
    public ObservableCollection<FormListRow> Rows { get; } = [];

    public ScreenCommand NewFormCommand { get; }

    public ScreenCommand<FormListRow> DeleteFormCommand { get; }

    /// <summary>A column's header clicked: the table is put in its order, or turned about when it's in it already.</summary>
    public ScreenCommand<FormsColumn> SortByCommand { get; }

    private string _searchText = string.Empty;

    /// <summary>What's typed into the list's search: the forms whose row or tooltips hold it show.</summary>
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

    private FormsFilter? _filter;

    /// <summary>Which of the forms the list has, searched or not; null for all of them.</summary>
    public FormsFilter? Filter
    {
        get => _filter;
        set
        {
            if (RaiseAndSetIfChanged(ref _filter, value))
            {
                RefreshTree();
            }
        }
    }

    private FormsColumn _sortedBy;

    /// <summary>The column the table is in order of, which its header shows with an arrow.</summary>
    public FormsColumn SortedBy
    {
        get => _sortedBy;
        private set => RaiseAndSetIfChanged(ref _sortedBy, value);
    }

    private bool _isReversed;

    /// <summary>Whether the column is read the other way about: the newest first, the highest number first.</summary>
    public bool IsReversed
    {
        get => _isReversed;
        private set => RaiseAndSetIfChanged(ref _isReversed, value);
    }

    /// <summary>The form's row, or null while the list doesn't show it (a search, a filter).</summary>
    public FormListRow? Find(int id) => _rows.Find(id) is { } row && Rows.Contains(row) ? row : null;

    /// <summary>The view's forms changed (a load, a save), or the search, the filter or the sort: the table follows.</summary>
    public void RefreshTree()
    {
        var text = SearchText.Trim();
        _rows.Merge(_host.Entries);
        List<FormListRow> wanted = [.. InOrder(_rows.RowsOf(_host.Entries).Where(r => (Filter?.Shows(r.Entry) ?? true) && (text.Length == 0 || r.Holds(text))))];
        if (_pending is { } pending)
        {
            wanted.Insert(0, pending);
        }

        ListSelection.Quietly(() =>
        {
            TreeRows.RemoveMissing(Rows, wanted);
            TreeRows.Arrange(Rows, wanted);
        });
        RaisePropertyChanged(nameof(Rows));
        SyncTreeSelection();
    }

    // The order the column picked gives. Only that column is turned about: within a status or a day, the newest stays first.
    private IEnumerable<FormListRow> InOrder(IEnumerable<FormListRow> rows)
    {
        var ordered = SortedBy switch
        {
            FormsColumn.Number => By(r => r.Entry.Number ?? string.Empty, StringComparer.Ordinal),
            FormsColumn.Status => By(r => r.Entry.Step, Comparer<int>.Default),
            _ => By(r => r.Entry.Date, Comparer<DateOnly>.Default),
        };
        return ordered.ThenByDescending(r => r.Entry.Date).ThenByDescending(r => r.Entry.Number, StringComparer.Ordinal).ThenByDescending(r => r.Entry.Id);

        IOrderedEnumerable<FormListRow> By<TKey>(Func<FormListRow, TKey> key, IComparer<TKey> comparer) =>
            IsReversed ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);
    }

    private void SortBy(FormsColumn column)
    {
        IsReversed = column == SortedBy && !IsReversed;
        SortedBy = column;
        _viewState.WriteList(_sortKey, IsReversed ? [column.ToString(), "down"] : [column.ToString()]);
        RefreshTree();
    }

    // The column's name, then "down" when it's reversed.
    private (FormsColumn Column, bool Reversed) ReadSort() =>
        _viewState.ReadList(_sortKey) is [var column, ..] saved && Enum.TryParse<FormsColumn>(column, out var sorted) && Enum.IsDefined(sorted)
            ? (sorted, saved.Contains("down"))
            : (FormsColumn.Date, true);

    /// <summary>New: a fresh form in a tab, and its row first in the table until it's saved.</summary>
    public void NewInList()
    {
        SearchText = string.Empty;
        if (!_host.StartNew())
        {
            return;
        }

        EndNewRow();
        _pending = FormListRow.New(_newTitle);
        Rows.Insert(0, _pending);
        SyncTreeSelection();
    }

    public override void EndNewRow()
    {
        if (_pending is { } row)
        {
            _pending = null;
            Rows.Remove(row);
        }
    }

    public void KeepOpen(FormListRow row)
    {
        if (!row.IsNew)
        {
            _host.KeepOpen(row.Entry.Id);
        }
    }

    /// <summary>The menu a right-click opens: on <paramref name="row"/>, or on the table's empty space when it's null.</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(FormListRow? row) => row switch
    {
        { IsNew: true } => [],
        not null =>
        [
            new("New", NewFormCommand) { Icon = AppIcon.Add },
            TreeMenuItem.Separator,
            new("Delete Draft", DeleteFormCommand, row) { Gesture = "Del", Icon = AppIcon.Delete, IsEnabled = row.Entry.CanDelete },
        ],
        _ => [new("New", NewFormCommand) { Icon = AppIcon.Add }],
    };

    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [FormListRow row] ? TreeMenuFor(row).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled) : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or FormListRow ? TreeMenuFor(node as FormListRow) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    protected override object? ShowingRow => _host.ShowingId is { } id ? Find(id) : _pending;

    protected override string PickedRecordsProperty => nameof(SelectedTreeNode);

    protected override void PickRowFromList(object row)
    {
        if (row is FormListRow { IsNew: false } picked && picked.Entry.Id != _host.ShowingId)
        {
            _host.Pick(picked.Entry.Id);
        }
    }

    protected override bool IsNewRow(object node) => node is FormListRow { IsNew: true };

    // A form is never named in the list.
    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }
}
