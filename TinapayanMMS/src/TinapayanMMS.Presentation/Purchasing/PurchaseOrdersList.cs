using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Trees;
using TinapayanMMS.UseCases.Purchasing;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>What the Purchase Orders list asks of its view, on top of what any record view's list asks (IRecordListHost).</summary>
public interface IPurchaseOrdersListHost : IRecordListHost
{
    IReadOnlyList<PurchaseOrderSummary> Summaries { get; }

    /// <summary>The saved order the tab showing holds; null for a new one, or none.</summary>
    int? ShowingId { get; }

    void Pick(int id);

    void KeepOpen(int id);

    void StartNew();

    /// <summary>Deletes a draft, once it's confirmed.</summary>
    Task DeleteAsync(int id);
}

/// <summary>Which column the Purchase Orders table is in order of (PurchaseOrdersList.SortedBy).</summary>
public enum PurchaseOrdersColumn
{
    /// <summary>The order's number.</summary>
    Number,

    /// <summary>Its step, from open to cancelled, the newest first within each.</summary>
    Status,

    /// <summary>The order's own Date, which starts at the day it's made.</summary>
    DateCreated,
}

/// <summary>
/// A row of the Purchase Orders table: an order as the list shows it, or a new one's until it's saved (<see cref="IsNew"/>),
/// kept while the order is listed, so a fresh copy updates it rather than replacing it and the row picked stays picked.
/// </summary>
public sealed class PurchaseOrderRow(PurchaseOrderSummary order) : ListTreeNode
{
    private PurchaseOrderSummary _order = order;

    public PurchaseOrderSummary Order
    {
        get => _order;
        internal set
        {
            if (_order != value)
            {
                _order = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(Title));
            }
        }
    }

    /// <summary>The PO Number column; "Draft" for one stored before orders were numbered on their first save.</summary>
    public override string Title => IsNew ? "New order" : Order.Number ?? "Draft";

    public override AppIcon? Icon => null;

    /// <summary>The table has no folders: every row is an order's.</summary>
    public override bool IsFolder => false;

    /// <summary>The row of a new order, not saved yet: it has no menu and loads nothing.</summary>
    public bool IsNew => Order.Id == 0;

    /// <summary>The Status column, in the words the order's form has.</summary>
    public string StatusText => IsNew ? "Not saved yet" : PurchaseOrdersState.StepText(Order.Status, Order.AllIn);

    /// <summary>How much has come, of an order part of which has, or that was completed short; null for any other.</summary>
    public string? ReceivedText => !IsNew && Order.Status is PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.ClosedShort
        ? $"{Order.ReceivedPercent.ToString(CultureInfo.CurrentCulture)}% received"
        : null;

    /// <summary>The Date Created column.</summary>
    public string DateText => IsNew ? string.Empty : Order.OrderedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    /// <summary>Whether the list's search finds the order: by anything its row shows, its supplier or how much has come.</summary>
    internal bool Holds(string text) =>
        new[] { Title, StatusText, DateText, Order.Supplier, ReceivedText }.Any(t => t?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>
/// The Purchase Orders list (PurchaseOrdersState.List; PurchaseOrdersListCard draws it): a table of the orders, a row each
/// with its number, status and date, searched by any of them or the supplier, in the order of whichever column was last
/// sorted by, which is remembered between visits; the newest first to start with. A click opens an order in the preview tab,
/// a double-click in a tab of its own. An order isn't renamed or moved, and only a draft is deleted from its row's menu.
/// </summary>
public sealed class PurchaseOrdersList : RecordList, IListTreeScreen
{
    /// <summary>What the table was last sorted by, kept between visits: the column's name, then "down" when it's reversed.</summary>
    public const string SortKey = "PurchaseOrders.Sort";

    private readonly IPurchaseOrdersListHost _host;
    private readonly IViewStateStore _viewState;
    private readonly TreeLeaves<PurchaseOrderSummary, PurchaseOrderRow> _rows = new(o => o.Id, o => new PurchaseOrderRow(o), (row, order) => row.Order = order);
    private PurchaseOrderRow? _pending;

    public PurchaseOrdersList(IPurchaseOrdersListHost host, IViewStateStore viewStateStore)
    {
        _host = host;
        _viewState = viewStateStore;
        (_sortedBy, _isReversed) = ReadSort(viewStateStore);
        NewFormCommand = new ScreenCommand(() => host.AfterUnsavedChangesAsync(NewInList));
        DeleteDraftCommand = new ScreenCommand<PurchaseOrderRow>(row => host.DeleteAsync(row.Order.Id), IsDraft);
        SortByCommand = ScreenCommand.Of<PurchaseOrdersColumn>(SortBy);
        RefreshTree();
    }

    /// <summary>The rows as the table draws them, top to bottom, a new order's first.</summary>
    public ObservableCollection<PurchaseOrderRow> Rows { get; } = [];

    public ScreenCommand NewFormCommand { get; }

    public ScreenCommand<PurchaseOrderRow> DeleteDraftCommand { get; }

    /// <summary>A column's header clicked: the table is put in its order, or turned about when it's in it already.</summary>
    public ScreenCommand<PurchaseOrdersColumn> SortByCommand { get; }

    private string _searchText = string.Empty;

    /// <summary>What's typed into the list's search: the orders whose number, status, date or supplier holds it show.</summary>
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

    private PurchaseOrdersColumn _sortedBy;

    /// <summary>The column the table is in order of, which its header shows with an arrow.</summary>
    public PurchaseOrdersColumn SortedBy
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

    /// <summary>The order's row, or null while the list doesn't show it (a search).</summary>
    public PurchaseOrderRow? Find(int id) => _rows.Find(id) is { } row && Rows.Contains(row) ? row : null;

    /// <summary>The view's orders changed (a load, a save), or the search or the sort: the table follows.</summary>
    public void RefreshTree()
    {
        var text = SearchText.Trim();
        _rows.Merge(_host.Summaries);
        List<PurchaseOrderRow> wanted = [.. InOrder(_rows.RowsOf(_host.Summaries).Where(r => text.Length == 0 || r.Holds(text)))];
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
    private IEnumerable<PurchaseOrderRow> InOrder(IEnumerable<PurchaseOrderRow> rows)
    {
        var ordered = SortedBy switch
        {
            PurchaseOrdersColumn.Number => By(r => r.Order.Number ?? string.Empty, StringComparer.Ordinal),
            PurchaseOrdersColumn.Status => By(StepOf, Comparer<int>.Default),
            _ => By(r => r.Order.OrderedOn, Comparer<DateOnly>.Default),
        };
        return ordered.ThenByDescending(r => r.Order.OrderedOn).ThenByDescending(r => r.Order.Number, StringComparer.Ordinal).ThenByDescending(r => r.Order.Id);

        IOrderedEnumerable<PurchaseOrderRow> By<TKey>(Func<PurchaseOrderRow, TKey> key, IComparer<TKey> comparer) =>
            IsReversed ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);
    }

    // The steps as an order goes through them, rather than by their words: what's still open comes first.
    private static int StepOf(PurchaseOrderRow row) => PurchaseOrderRules.Now(row.Order.Status) switch
    {
        PurchaseOrderStatus.Placed => 0,
        PurchaseOrderStatus.PartlyReceived => row.Order.AllIn ? 2 : 1,
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => 3,
        _ => 4,
    };

    private void SortBy(PurchaseOrdersColumn column)
    {
        IsReversed = column == SortedBy && !IsReversed;
        SortedBy = column;
        _viewState.WriteList(SortKey, IsReversed ? [column.ToString(), "down"] : [column.ToString()]);
        RefreshTree();
    }

    private static (PurchaseOrdersColumn Column, bool Reversed) ReadSort(IViewStateStore viewState) =>
        viewState.ReadList(SortKey) is [var column, ..] saved && Enum.TryParse<PurchaseOrdersColumn>(column, out var sorted) && Enum.IsDefined(sorted)
            ? (sorted, saved.Contains("down"))
            : (PurchaseOrdersColumn.DateCreated, true);

    /// <summary>New: a fresh form in a tab, and its row first in the table until it's saved.</summary>
    public void NewInList()
    {
        SearchText = string.Empty;
        _host.StartNew();
        EndNewRow();
        _pending = new PurchaseOrderRow(new PurchaseOrderSummary(0, null, PurchaseOrderStatus.Placed, default, 0, string.Empty, null, 0m, 0, null));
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

    public void KeepOpen(PurchaseOrderRow row)
    {
        if (!row.IsNew)
        {
            _host.KeepOpen(row.Order.Id);
        }
    }

    /// <summary>The menu a right-click opens: on <paramref name="row"/>, or on the table's empty space when it's null.</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(PurchaseOrderRow? row) => row switch
    {
        { IsNew: true } => [],
        not null =>
        [
            new("New", NewFormCommand) { Icon = AppIcon.Add },
            TreeMenuItem.Separator,
            new("Delete Draft", DeleteDraftCommand, row) { Gesture = "Del", Icon = AppIcon.Delete, IsEnabled = IsDraft(row) },
        ],
        _ => [new("New", NewFormCommand) { Icon = AppIcon.Add }],
    };

    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [PurchaseOrderRow row] ? TreeMenuFor(row).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled) : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or PurchaseOrderRow ? TreeMenuFor(node as PurchaseOrderRow) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    protected override object? ShowingRow => _host.ShowingId is { } id ? Find(id) : _pending;

    protected override string PickedRecordsProperty => nameof(SelectedTreeNode);

    protected override void PickRowFromList(object row)
    {
        if (row is PurchaseOrderRow { IsNew: false } picked && picked.Order.Id != _host.ShowingId)
        {
            _host.Pick(picked.Order.Id);
        }
    }

    protected override bool IsNewRow(object node) => node is PurchaseOrderRow { IsNew: true };

    // An order is never named in the list.
    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }

    // One never numbered: a numbered order is deleted from its form, by an administrator (docs/adr/0027).
    private static bool IsDraft(PurchaseOrderRow row) => row is { IsNew: false, Order.Number: null };
}
