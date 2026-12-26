using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Presentation.Trees;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.Presentation.Items;

/// <summary>What the Items list asks of its view, on top of what any record view's list asks (IRecordListHost).</summary>
public interface IItemsListHost : IRecordListHost
{
    IReadOnlyList<ItemSummary> Items { get; }

    IReadOnlyList<Choice> Categories { get; }

    /// <summary>The saved item the form showing holds; null for a new one, or none.</summary>
    ItemSummary? SelectedItem { get; }

    /// <summary>The category the form showing has picked.</summary>
    int? EditingCategoryId { get; }

    void Pick(ItemSummary item);

    void KeepOpen(ItemSummary item);

    bool StartNew(int? categoryId);

    bool StartCopyOf(ItemSummary item);

    void NameNew(string name);

    void ClearNewName();

    void Renamed(int id, string name);

    void Moved(IReadOnlyList<ItemMove> moves);
}

/// <summary>
/// The Items list (ItemsState.List; ItemsListCard draws it): a table of the items, searched by code or name, a row each
/// with its category and what it has in stock, in the order of whichever column the user last sorted by, which is
/// remembered between visits. Inflow's way, in place of the folders by category this list had until 2026-12-18: categories
/// are added, renamed and deleted in Settings → Categories, and an item is filed by Move To or on its own form. The rows
/// picked, the row menu and its keys, the moves and their Undo, and naming in place. Items aren't deleted: one no longer
/// kept is made inactive on its form.
/// </summary>
public sealed class ItemsList : RecordList, IListTreeScreen
{
    /// <summary>What the table was last sorted by, kept between visits: the column's name, then "down" when it's reversed.</summary>
    public const string SortKey = "Items.Sort";

    private readonly IItemsListHost _host;
    private readonly IItemEditor _editor;
    private readonly IViewStateStore _viewState;
    private IReadOnlyList<ItemMove> _moveUndo = [];

    public ItemsList(IItemsListHost host, IItemEditor editor, IViewStateStore viewStateStore)
    {
        _host = host;
        _editor = editor;
        _viewState = viewStateStore;
        (_sortedBy, _isReversed) = ReadSort(viewStateStore);

        MoveItemsCommand = new ScreenCommand<IReadOnlyList<ItemMove>>(moves => host.RunSafelyAsync(() => MoveItemsAsync(moves, isUndo: false)));
        UndoMoveCommand = new ScreenCommand(() => host.RunSafelyAsync(() => MoveItemsAsync(_moveUndo, isUndo: true)), () => MoveNotice is not null);
        NewItemInCommand = new ScreenCommand<ItemRow?>(row => host.AfterUnsavedChangesAsync(() => NewInList(ItemRows.NewItemCategory(row ?? SelectedTreeNode))));
        RenameItemCommand = ScreenCommand.Of<ItemRow>(BeginRenameItem);
        CopyItemCommand = new ScreenCommand<ItemRow>(async row =>
        {
            var isStarted = false;
            await host.AfterUnsavedChangesAsync(() => isStarted = host.StartCopyOf(row.Item));
            if (isStarted)
            {
                Copied?.Invoke();
            }
        });
        SortByCommand = ScreenCommand.Of<ItemsColumn>(SortBy);
        RefreshTree();
    }

    /// <summary>The rows of the table, in order, with the new item's first while one is being named.</summary>
    public ItemRows Table { get; } = new();

    /// <summary>The items the search leaves showing, in the table's order.</summary>
    public IReadOnlyList<ItemSummary> VisibleItems { get; private set; } = [];

    private string _searchText = string.Empty;

    /// <summary>What's typed into the list's search: the items whose code or name holds it show.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value ?? string.Empty))
            {
                CancelTreeName();
                RefreshTree();
            }
        }
    }

    private ItemsColumn _sortedBy;

    /// <summary>The column the table is in order of, which its header shows with an arrow.</summary>
    public ItemsColumn SortedBy
    {
        get => _sortedBy;
        private set => RaiseAndSetIfChanged(ref _sortedBy, value);
    }

    private bool _isReversed;

    /// <summary>Whether the column is read the other way about: Z to A, most stock first.</summary>
    public bool IsReversed
    {
        get => _isReversed;
        private set => RaiseAndSetIfChanged(ref _isReversed, value);
    }

    public IReadOnlyList<ItemRow> SelectedTreeItems => [.. SelectedTreeNodes.OfType<ItemRow>().Where(r => !r.IsNew)];

    public ScreenCommand<IReadOnlyList<ItemMove>> MoveItemsCommand { get; }

    public ScreenCommand UndoMoveCommand { get; }

    /// <summary>New Item, from the toolbar or a row's menu: its row named in place, in the row's category.</summary>
    public ScreenCommand<ItemRow?> NewItemInCommand { get; }

    public ScreenCommand<ItemRow> RenameItemCommand { get; }

    /// <summary>Copy: a new item in the item's category with its units, reorder figures, place and suppliers, named "… Copy".</summary>
    public ScreenCommand<ItemRow> CopyItemCommand { get; }

    public event Action? Copied;

    /// <summary>A column's header clicked: the table is put in its order, or turned about when it's in it already.</summary>
    public ScreenCommand<ItemsColumn> SortByCommand { get; }

    /// <summary>The view's lists changed (a load, a save): the table follows, searched and in order.</summary>
    public void RefreshTree()
    {
        var text = SearchText.Trim();
        var found = _host.Items
            .Where(i => text.Length == 0 || i.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        VisibleItems = [.. InOrder(found)];
        ListSelection.Quietly(() => Table.Refresh(VisibleItems));
        RaisePropertyChanged(nameof(Table));
        SyncTreeSelection();
    }

    // The order the column picked gives, by name within it. Only that column is turned about where the header says so:
    // the names within it stay A to Z, and an item filed in no category comes after those that are, whichever way the
    // Category column is read. A name is read as the user's language reads it.
    private IEnumerable<ItemSummary> InOrder(IEnumerable<ItemSummary> items)
    {
        var names = StringComparer.CurrentCultureIgnoreCase;
        return SortedBy switch
        {
            ItemsColumn.Category => ByName(IsReversed
                ? items.OrderBy(i => i.CategoryName is null).ThenByDescending(i => i.CategoryName, names)
                : items.OrderBy(i => i.CategoryName is null).ThenBy(i => i.CategoryName, names)),
            ItemsColumn.Stock => ByName(IsReversed ? items.OrderByDescending(i => i.OnHand) : items.OrderBy(i => i.OnHand)),
            _ => IsReversed ? items.OrderByDescending(i => i.Name, names) : items.OrderBy(i => i.Name, names),
        };

        IOrderedEnumerable<ItemSummary> ByName(IOrderedEnumerable<ItemSummary> ordered) => ordered.ThenBy(i => i.Name, names);
    }

    private void SortBy(ItemsColumn column)
    {
        IsReversed = column == SortedBy && !IsReversed;
        SortedBy = column;
        _viewState.WriteList(SortKey, IsReversed ? [column.ToString(), "down"] : [column.ToString()]);
        CancelTreeName();
        RefreshTree();
    }

    private static (ItemsColumn Column, bool Reversed) ReadSort(IViewStateStore viewState) =>
        viewState.ReadList(SortKey) is [var column, ..] saved && Enum.TryParse<ItemsColumn>(column, out var sorted)
            ? (sorted, saved.Contains("down"))
            : (ItemsColumn.Name, false);

    protected override object? ShowingRow => _host.SelectedItem is { } item ? Table.Find(item.Id) : Table.PendingItem;

    protected override string PickedRecordsProperty => nameof(SelectedTreeItems);

    protected override void PickRowFromList(object row)
    {
        if (row is ItemRow { IsNew: false } picked && picked.Item.Id != _host.SelectedItem?.Id)
        {
            _host.Pick(picked.Item);
        }
    }

    public void KeepOpen(ItemRow row)
    {
        if (!row.IsNew)
        {
            _host.KeepOpen(row.Item);
        }
    }

    private async Task MoveItemsAsync(IReadOnlyList<ItemMove> moves, bool isUndo)
    {
        if (moves.Count == 0)
        {
            return;
        }

        var undo = moves
            .Select(m => _host.Items.FirstOrDefault(i => i.Id == m.ItemId))
            .OfType<ItemSummary>()
            .Select(i => new ItemMove(i.Id, i.CategoryId))
            .ToList();
        var picked = SelectedTreeNodes.ToList();
        var ids = moves.Select(m => m.ItemId).ToList();
        await _editor.MoveAsync(new ItemMoves(moves, _host.SavedVersionsFor(ids)), CancellationToken.None);
        await _host.LoadAfterSavingAsync(ids);
        _host.Moved(moves);
        ListSelection.Restore(picked, r => r is not ItemRow row || Table.Find(row.Item.Id) == row);
        _moveUndo = isUndo ? [] : undo;
        MoveNotice = isUndo ? null : MoveNoticeFor(moves);
    }

    private string MoveNoticeFor(IReadOnlyList<ItemMove> moves)
    {
        var what = moves.Count == 1 && _host.Items.FirstOrDefault(i => i.Id == moves[0].ItemId) is { } one ? one.Name : $"{moves.Count} items";
        var categoryId = moves[0].CategoryId;
        return moves.All(m => m.CategoryId == categoryId)
            ? $"Moved {what} to {(categoryId is { } id ? _host.Categories.FirstOrDefault(c => c.Id == id)?.Name : NoCategoryTitle)}"
            : $"Moved {what}";
    }

    /// <summary>What the Category column shows for an item filed in none, and the last place Move To offers.</summary>
    public const string NoCategoryTitle = "No Category";

    /// <summary>The menu a right-click opens: on <paramref name="row"/>, or on the table's empty space when it's null.</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(ItemRow? row) => row switch
    {
        { IsNew: true } => [],
        not null => ItemsMenu(SelectedTreeItems is var picked && picked.Contains(row) ? picked : [row]),
        _ => [new("New Item", NewItemInCommand) { Icon = AppIcon.Add }],
    };

    /// <summary>The item a key runs with the one row picked, as its menu shows the key (F2); null for none, or several rows.</summary>
    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [ItemRow row] ? TreeMenuFor(row).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled) : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or ItemRow ? TreeMenuFor(node as ItemRow) : [];

    /// <summary>Nothing is dragged in the table: an item is filed by Move To, or on its own form.</summary>
    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    private List<TreeMenuItem> ItemsMenu(IReadOnlyList<ItemRow> rows)
    {
        var items = rows.Select(r => r.Item).ToList();
        List<TreeMenuItem> places =
        [
            .. _host.Categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Select(c =>
            {
                var moves = ItemRows.MovesTo(c.Id, items);
                return new TreeMenuItem(c.Name, MoveItemsCommand, moves) { IsEnabled = moves.Count > 0 };
            }),
            new TreeMenuItem(NoCategoryTitle, MoveItemsCommand, ItemRows.MovesTo((int?)null, items)) { IsEnabled = items.Any(i => i.CategoryId is not null) },
        ];
        List<TreeMenuItem> menu =
        [
            new($"Move {(items.Count == 1 ? string.Empty : $"{items.Count} Items ")}to") { Icon = AppIcon.Move, Items = places, IsEnabled = places.Any(p => p.IsEnabled) },
        ];
        if (rows is [var row])
        {
            menu.AddRange(
            [
                TreeMenuItem.Separator,
                new("Rename", RenameItemCommand, row) { Gesture = "F2", Icon = AppIcon.Rename },
                new("Copy", CopyItemCommand, row) { Icon = AppIcon.Copy },
                TreeMenuItem.Separator,
                new("New Item", NewItemInCommand, row) { Icon = AppIcon.Add },
            ]);
        }

        return menu;
    }

    private void BeginRenameItem(ItemRow row)
    {
        if (row.IsNew)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(row, row.Item.Name);
    }

    /// <summary>
    /// New and New Item: a fresh form for a new item in <paramref name="categoryId"/>, and its row first in the table, picked,
    /// with its name ready to be typed. The name typed goes into the form, and the row stays until Save files the item.
    /// </summary>
    public void NewInList(int? categoryId = null)
    {
        CancelTreeName();
        SearchText = string.Empty;
        if (!_host.StartNew(categoryId))
        {
            return;
        }

        const string title = "New item";
        var row = Table.BeginNewItem(new ItemSummary(0, title, _host.EditingCategoryId, CategoryNameOf(_host.EditingCategoryId), string.Empty, 0m, true, null, null));
        ListNaming.Start(row, title);
    }

    private string? CategoryNameOf(int? categoryId) => categoryId is { } id ? _host.Categories.FirstOrDefault(c => c.Id == id)?.Name : null;

    public override void EndNewRow() => ListNaming.EndNewRow(Table.PendingItem, Table.EndNewItem);

    protected override bool IsNewRow(object node) => node is ItemRow { IsNew: true };

    protected override async Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text)
    {
        switch (edit.Node)
        {
            case ItemRow { IsNew: true } row:
                _host.NameNew(name);
                row.Item = row.Item with { Name = name };
                break;
            case ItemRow row:
                await _host.RunSafelyAsync(() => RenameItemToAsync(row, name));
                if (_host.ErrorMessage is not null && Table.Find(row.Item.Id) is { } stillListed)
                {
                    ListNaming.Edit = edit with { Node = stillListed, InitialText = text };
                }

                break;
        }
    }

    protected override void TreeNameCancelled(object node)
    {
        if (node is ItemRow { IsNew: true })
        {
            EndNewRow();
            _host.ClearNewName();
        }
    }

    private async Task RenameItemToAsync(ItemRow row, string name)
    {
        var id = row.Item.Id;
        await _editor.RenameAsync(new ItemRename(id, name, _host.SavedVersionsFor([id])), CancellationToken.None);
        await _host.LoadAfterSavingAsync([id]);
        _host.Renamed(id, name.Trim());
    }
}
