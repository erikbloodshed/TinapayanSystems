using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Presentation.Trees;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;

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

    Task LoadAsync();

    void Pick(ItemSummary item);

    void KeepOpen(ItemSummary item);

    void StartNew(int? categoryId);

    void StartCopyOf(ItemSummary item);

    void NameNew(string name);

    void ClearNewName();

    void Renamed(int id, string name);

    void Moved(IReadOnlyList<ItemMove> moves);

    void CategoryDeleted(int categoryId);
}

/// <summary>
/// The Items list (ItemsState.List; ItemsListCard draws it): the items, searched by code or name, filed in a folder for their
/// category; the rows picked, its menus and keys, moves and their Undo, naming in place, and the categories as its folders.
/// TinapayanRMS's RawMaterialsList, for items. Items aren't deleted: one no longer kept is made inactive on its form.
/// </summary>
public sealed class ItemsList : RecordList, IListTreeScreen, IDisposable
{
    public const string ClosedFoldersKey = "Items.ClosedFolders";

    private readonly IItemsListHost _host;
    private readonly IItemEditor _editor;
    private readonly ICategoryEditor _categoryEditor;
    private readonly FolderStateWriter _closedFoldersWriter;
    private IReadOnlyList<ItemMove> _moveUndo = [];

    public ItemsList(IItemsListHost host, IItemEditor editor, ICategoryEditor categoryEditor, IViewStateStore viewStateStore)
    {
        _host = host;
        _editor = editor;
        _categoryEditor = categoryEditor;
        ItemTree = new ItemTree(FolderMemory.Read(viewStateStore, ClosedFoldersKey));
        _closedFoldersWriter = new FolderStateWriter(viewStateStore, ClosedFoldersKey, ItemTree.ExpansionChanged, ItemTree.ClosedFolderKeys);

        MoveItemsCommand = new ScreenCommand<IReadOnlyList<ItemMove>>(moves => host.RunSafelyAsync(() => MoveItemsAsync(moves, isUndo: false)));
        UndoMoveCommand = new ScreenCommand(() => host.RunSafelyAsync(() => MoveItemsAsync(_moveUndo, isUndo: true)), () => MoveNotice is not null);
        NewItemInCommand = new ScreenCommand<ItemFolderNode?>(folder => host.AfterUnsavedChangesAsync(() => NewInList(ItemTree.NewItemCategory(folder ?? SelectedTreeNode))));
        RenameItemCommand = ScreenCommand.Of<ItemLeafNode>(BeginRenameItem);
        CopyItemCommand = new ScreenCommand<ItemLeafNode>(async leaf =>
        {
            await host.AfterUnsavedChangesAsync(() => host.StartCopyOf(leaf.Item));
            Copied?.Invoke();
        });
        NewCategoryCommand = ScreenCommand.Of(() => BeginNewFolderIn(ItemFolderNode.NewFolderTitle));
        RenameCategoryCommand = ScreenCommand.Of<ItemFolderNode>(BeginRenameCategory);
        DeleteCategoryCommand = new ScreenCommand<ItemFolderNode>(DeleteCategoryAsync);
        ExpandAllCommand = ScreenCommand.Of(ItemTree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(ItemTree.CollapseAll);
        RefreshTree();
    }

    public ItemTree ItemTree { get; }

    /// <summary>The items the search leaves showing, by name.</summary>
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

    public IReadOnlyList<ItemLeafNode> SelectedTreeItems => [.. SelectedTreeNodes.OfType<ItemLeafNode>().Where(l => !l.IsNew)];

    public ScreenCommand<IReadOnlyList<ItemMove>> MoveItemsCommand { get; }

    public ScreenCommand UndoMoveCommand { get; }

    /// <summary>New Item Here, or with no folder (the toolbar, empty space) beside the row picked: its row named in place.</summary>
    public ScreenCommand<ItemFolderNode?> NewItemInCommand { get; }

    public ScreenCommand<ItemLeafNode> RenameItemCommand { get; }

    /// <summary>Copy: a new item in the item's category with its units, reorder figures, place, expiry and suppliers, named "… Copy".</summary>
    public ScreenCommand<ItemLeafNode> CopyItemCommand { get; }

    public event Action? Copied;

    public ScreenCommand NewCategoryCommand { get; }

    public ScreenCommand<ItemFolderNode> RenameCategoryCommand { get; }

    public ScreenCommand<ItemFolderNode> DeleteCategoryCommand { get; }

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    /// <summary>The view's lists changed (a load, a save): the tree follows.</summary>
    public void RefreshTree()
    {
        var text = SearchText.Trim();
        VisibleItems = [.. _host.Items
            .Where(i => text.Length == 0 || i.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || i.Code.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)];
        ListSelection.Quietly(() => ItemTree.Refresh(_host.Categories, VisibleItems, isFiltered: text.Length > 0));
        if (SelectedTreeNode is not ItemFolderNode)
        {
            SyncTreeSelection();
        }
    }

    protected override object? ShowingRow => _host.SelectedItem is { } item ? ItemTree.Find(item.Id) : ItemTree.PendingItem;

    protected override string PickedRecordsProperty => nameof(SelectedTreeItems);

    protected override void PickRowFromList(object row)
    {
        if (row is ItemLeafNode { IsNew: false } leaf && leaf.Item.Id != _host.SelectedItem?.Id)
        {
            _host.Pick(leaf.Item);
        }
    }

    public void KeepOpen(ItemTreeNode node)
    {
        if (node is ItemLeafNode { IsNew: false } leaf)
        {
            _host.KeepOpen(leaf.Item);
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
        ListSelection.Restore(picked, r => r is not ItemLeafNode leaf || ItemTree.Find(leaf.Item.Id) == leaf);
        _moveUndo = isUndo ? [] : undo;
        MoveNotice = isUndo ? null : MoveNoticeFor(moves);
    }

    private string MoveNoticeFor(IReadOnlyList<ItemMove> moves)
    {
        var what = moves.Count == 1 && _host.Items.FirstOrDefault(i => i.Id == moves[0].ItemId) is { } one ? one.Name : $"{moves.Count} items";
        var categoryId = moves[0].CategoryId;
        return moves.All(m => m.CategoryId == categoryId)
            ? $"Moved {what} to {(categoryId is { } id ? _host.Categories.FirstOrDefault(c => c.Id == id)?.Name : ItemFolderNode.NoCategoryTitle)}"
            : $"Moved {what}";
    }

    /// <summary>The menu a right-click opens: on <paramref name="node"/>'s row, or on the list's empty space when it's null.</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(ItemTreeNode? node) => node switch
    {
        ItemLeafNode { IsNew: true } or ItemFolderNode { IsNewFolder: true } => [],
        ItemLeafNode leaf => ItemsMenu(SelectedTreeItems is var picked && picked.Contains(leaf) ? picked : [leaf]),
        ItemFolderNode folder => FolderMenu(folder),
        _ => EmptySpaceMenu(),
    };

    /// <summary>The item a key runs with the one row picked, as its menu shows the key (F2, Del); null for none, or several rows.</summary>
    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [ItemTreeNode node] ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled) : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or ItemTreeNode ? TreeMenuFor(node as ItemTreeNode) : [];

    bool IListTreeScreen.CanDrag(object node) => node is ItemLeafNode { IsNew: false };

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => DropMoves(nodes, target).Count > 0;

    async Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target)
    {
        var moves = DropMoves(nodes, target);
        if (moves.Count == 0 || !MoveItemsCommand.CanExecute(moves))
        {
            return null;
        }

        await MoveItemsCommand.ExecuteAsync(moves);
        return ItemTree.Find(moves[0].ItemId);
    }

    private static IReadOnlyList<ItemMove> DropMoves(IEnumerable<object> nodes, object? target) =>
        nodes.ToList() is { Count: > 0 } dragging && dragging.All(node => node is ItemLeafNode)
            ? ItemTree.MovesTo(target as ItemTreeNode, dragging.Cast<ItemLeafNode>().Select(leaf => leaf.Item))
            : [];

    private List<TreeMenuItem> ItemsMenu(IReadOnlyList<ItemLeafNode> leaves)
    {
        var items = leaves.Select(l => l.Item).ToList();
        List<TreeMenuItem> folders =
        [
            .. _host.Categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Select(c =>
            {
                var moves = ItemTree.MovesTo(c.Id, items);
                return new TreeMenuItem(c.Name, MoveItemsCommand, moves) { IsEnabled = moves.Count > 0 };
            }),
            new TreeMenuItem(ItemFolderNode.NoCategoryTitle, MoveItemsCommand, ItemTree.MovesTo((int?)null, items)) { IsEnabled = items.Any(i => i.CategoryId is not null) },
        ];
        List<TreeMenuItem> menu =
        [
            new($"Move {(items.Count == 1 ? string.Empty : $"{items.Count} Items ")}to") { Icon = AppIcon.Move, Items = folders, IsEnabled = folders.Any(f => f.IsEnabled) },
        ];
        if (leaves is [var leaf])
        {
            menu.AddRange(
            [
                TreeMenuItem.Separator,
                new("Rename", RenameItemCommand, leaf) { Gesture = "F2", Icon = AppIcon.Rename },
                new("Copy", CopyItemCommand, leaf) { Icon = AppIcon.Copy },
            ]);
        }

        return menu;
    }

    private List<TreeMenuItem> FolderMenu(ItemFolderNode folder)
    {
        List<TreeMenuItem> menu =
        [
            new("New Item Here", NewItemInCommand, folder) { Icon = AppIcon.Add },
            TreeMenuItem.Separator,
            new("New Folder", NewCategoryCommand) { Icon = AppIcon.NewFolder },
        ];
        if (!folder.IsNoCategory)
        {
            // Every item in it, not just a search's matches: the database won't delete a category anything is in.
            var holds = _host.Items.Count(i => i.CategoryId == folder.CategoryId);
            menu.Add(new("Rename Category", RenameCategoryCommand, folder) { Gesture = "F2", Icon = AppIcon.Rename });
            menu.Add(new(holds == 0 ? "Delete Category" : $"Delete Category (holds {holds})", DeleteCategoryCommand, folder)
            {
                Gesture = "Del",
                Icon = AppIcon.Delete,
                IsEnabled = holds == 0,
            });
        }

        menu.AddRange([TreeMenuItem.Separator, new("Expand All", ExpandAllCommand), new("Collapse All", CollapseAllCommand)]);
        return menu;
    }

    private List<TreeMenuItem> EmptySpaceMenu() =>
    [
        new("New Item", NewItemInCommand) { Icon = AppIcon.Add },
        new("New Folder", NewCategoryCommand) { Icon = AppIcon.NewFolder },
        TreeMenuItem.Separator,
        new("Expand All", ExpandAllCommand),
        new("Collapse All", CollapseAllCommand),
    ];

    private void BeginRenameItem(ItemLeafNode leaf)
    {
        if (leaf.IsNew)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(leaf, leaf.Item.Name);
    }

    private void BeginRenameCategory(ItemFolderNode folder)
    {
        if (_host.Categories.FirstOrDefault(c => c.Id == folder.CategoryId) is not { } category)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(folder, category.Name);
    }

    private void BeginNewFolderIn(string text)
    {
        CancelTreeName();
        SearchText = string.Empty;
        ListNaming.Start(ItemTree.BeginNewFolder(), text, "A category for items. Give it a code format in Settings → Categories.");
    }

    /// <summary>
    /// New and New Item Here: a fresh form for a new item in <paramref name="categoryId"/>, and its row in the list, picked,
    /// with its name ready to be typed. The name typed goes into the form, and the row stays until Save files the item.
    /// </summary>
    public void NewInList(int? categoryId = null)
    {
        CancelTreeName();
        SearchText = string.Empty;
        _host.StartNew(categoryId);
        const string title = "New item";
        var row = ItemTree.BeginNewItem(new ItemSummary(0, string.Empty, title, _host.EditingCategoryId, true, null, null));
        ListNaming.Start(row, title);
    }

    public override void EndNewRow() => ListNaming.EndNewRow(ItemTree.PendingItem, ItemTree.EndNewItem);

    protected override bool IsNewRow(object node) => node is ItemLeafNode { IsNew: true } or ItemFolderNode { IsNewFolder: true };

    protected override async Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text)
    {
        switch (edit.Node)
        {
            case ItemLeafNode { IsNew: true } row:
                _host.NameNew(name);
                row.Item = row.Item with { Name = name };
                break;
            case ItemLeafNode leaf:
                await _host.RunSafelyAsync(() => RenameItemToAsync(leaf, name));
                if (_host.ErrorMessage is not null && ItemTree.Find(leaf.Item.Id) is { } stillListed)
                {
                    ListNaming.Edit = edit with { Node = stillListed, InitialText = text };
                }

                break;
            case ItemFolderNode { IsNewFolder: true } folder:
                ListNaming.EndNewRow(folder, ItemTree.EndNewFolder);
                await _host.RunSafelyAsync(() => AddCategoryAsync(name));
                if (_host.ErrorMessage is not null)
                {
                    BeginNewFolderIn(text);
                }

                break;
            case ItemFolderNode folder:
                await _host.RunSafelyAsync(() => RenameCategoryToAsync(folder, name));
                if (_host.ErrorMessage is not null && _host.Categories.Any(c => c.Id == folder.CategoryId))
                {
                    ListNaming.Edit = edit with { InitialText = text };
                }

                break;
        }
    }

    protected override void TreeNameCancelled(object node)
    {
        switch (node)
        {
            case ItemLeafNode { IsNew: true }:
                EndNewRow();
                _host.ClearNewName();
                break;
            case ItemFolderNode { IsNewFolder: true } folder:
                ListNaming.EndNewRow(folder, ItemTree.EndNewFolder);
                break;
        }
    }

    private async Task RenameItemToAsync(ItemLeafNode leaf, string name)
    {
        var id = leaf.Item.Id;
        await _editor.RenameAsync(new ItemRename(id, name, _host.SavedVersionsFor([id])), CancellationToken.None);
        await _host.LoadAfterSavingAsync([id]);
        _host.Renamed(id, name.Trim());
    }

    /// <summary>Adds a category named <paramref name="name"/> and picks its folder; one of that name there already is picked instead.</summary>
    private async Task AddCategoryAsync(string name)
    {
        var category = _host.Categories.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (category is null)
        {
            await _categoryEditor.SaveAsync(new([new CategoryDetail(0, name, null)], [], []), CancellationToken.None);
            await _host.LoadAsync();
            category = _host.Categories.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (category is not null && ItemTree.CategoryFolder(category.Id) is { } folder)
        {
            SelectedTreeNode = folder;
        }
    }

    private async Task RenameCategoryToAsync(ItemFolderNode folder, string name)
    {
        var stored = (await _categoryEditor.GetAllAsync(CancellationToken.None)).FirstOrDefault(c => c.Id == folder.CategoryId);
        if (stored is null)
        {
            return;
        }

        await _categoryEditor.SaveAsync(new([], [stored with { Name = name }], []), CancellationToken.None);
        await _host.LoadAsync();
    }

    /// <summary>Delete Category, once it's confirmed: only for one no item is in, which is all the database allows.</summary>
    private Task DeleteCategoryAsync(ItemFolderNode folder)
    {
        if (_host.Categories.FirstOrDefault(c => c.Id == folder.CategoryId) is not { } category || _host.Items.Any(i => i.CategoryId == category.Id))
        {
            return Task.CompletedTask;
        }

        return _host.RunWithConfirmationAsync(
            $"Delete the '{category.Name}' category? It holds no items. This can't be undone.",
            async () =>
            {
                await _categoryEditor.SaveAsync(new([], [], [category.Id]), CancellationToken.None);
                await _host.LoadAsync();
                _host.CategoryDeleted(category.Id);
            });
    }

    public void Dispose()
    {
        _closedFoldersWriter.Dispose();
        ItemTree.Dispose();
    }
}
