using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using DynamicData;
using DynamicData.Binding;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Trees;
using TinapayanRMS.UseCases.SubRecipes;

namespace TinapayanRMS.Presentation.SubRecipes;

/// <summary>
/// What the Sub-Recipes list asks of its view, on top of what any record screen's list asks: the form showing, and what
/// the list's actions do to the forms holding the sub-recipes they act on (SubRecipesState).
/// </summary>
public interface ISubRecipesListHost : IRecordListHost
{
    /// <summary>The sub-recipe the form showing is for, whose row the list picks; null for a new one, or no form.</summary>
    StandaloneSubRecipeRow? SelectedRow { get; }

    /// <summary>The role the form showing is in, which a new sub-recipe's row is filed under.</summary>
    SubRecipeRole? EditingRole { get; }

    /// <summary>Reads the view's lists again (its LoadCommand), keeping every form and what's typed into it.</summary>
    Task LoadAsync();

    /// <summary>A sub-recipe's row picked in the list: it shows in its own tab, or the preview tab.</summary>
    void Pick(StandaloneSubRecipeRow row);

    /// <summary>A sub-recipe's row double-clicked in the list: it shows in a tab that stays, not the preview tab.</summary>
    void KeepOpen(StandaloneSubRecipeRow row);

    /// <summary>A fresh form for a new sub-recipe in <paramref name="role"/>, or the first role, in the preview tab.</summary>
    void StartNew(SubRecipeRole? role);

    /// <summary>Deletes the sub-recipe once it's confirmed, as a form's Delete does.</summary>
    Task DeleteAsync(StandaloneSubRecipeRow row);

    /// <summary>The name typed into the new sub-recipe's row goes into the form showing, as typed there: one undo step.</summary>
    void NameNew(string name);

    /// <summary>The new sub-recipe's row went with Esc: the name its form was given goes too, as no edit of the user's.</summary>
    void ClearNewName();

    /// <summary>A sub-recipe was renamed in the list, saved: the form holding it, if any, and its undo steps take the name as given.</summary>
    void Renamed(int id, string name);

    /// <summary>Sub-recipes were moved to other roles, saved: the forms holding them, and their undo steps, take the roles as given.</summary>
    void Moved(IReadOnlyList<SubRecipeMove> moves);

    /// <summary>A role was deleted: every form's undo steps forget it, so none puts back a role there's no longer any of.</summary>
    void RoleDeleted(int roleId);

    /// <summary>Whether a form holds the sub-recipe <paramref name="id"/> with changes not saved yet.</summary>
    bool HasUnsavedChangesFor(int id);

    /// <summary>Whether <paramref name="name"/> is a raw material's already, as the view last loaded them: a made ingredient's name can't be.</summary>
    bool IsMaterialName(string name);
}

/// <summary>
/// The Sub-Recipes list (through SubRecipesState.List; SubRecipesListCard draws it): the standalone sub-recipes,
/// searched by name and filed in a folder for each role, the rows picked, its menus and keys, moves and their Undo, naming in
/// place, the roles as its folders, and Make In-House. What its actions do to the forms holding the sub-recipes they act
/// on, it asks of the view (<see cref="ISubRecipesListHost"/>).
/// </summary>
public sealed class SubRecipesList : RecordList, IListTreeScreen, IDisposable
{
    /// <summary>The view state key the closed folders of the Sub-Recipes list are kept under (IViewStateStore).</summary>
    public const string ClosedFoldersKey = "SubAssemblies.ClosedFolders"; // the name it had before 2026-12-05, kept so the view state still finds it

    /// <summary>What the name box on a role's folder says when pointed at: the prompts used to say it.</summary>
    private const string RoleHint =
        "A role: a folder here, and a section in the recipes that use it. Its place and whether products own it are set in Settings → Recipe Roles.";

    private readonly ISubRecipesListHost _host;
    private readonly ObservableCollection<SubRecipeRole> _roles;
    private readonly InHouseIngredientMaker _inHouse;
    private readonly ISubRecipeEditor _editor;
    private readonly ISubRecipeRoleEditor _roleEditor;
    private readonly SourceCache<StandaloneSubRecipeRow, int> _rowCache = new(r => r.Id);
    private readonly ReadOnlyObservableCollection<StandaloneSubRecipeRow> _rows;
    private readonly ReadOnlyObservableCollection<StandaloneSubRecipeRow> _visibleRows;
    private readonly FolderStateWriter _closedFoldersWriter;

    /// <summary>Each search typed, what the list's filter follows: the sub-recipes whose name holds it.</summary>
    private readonly BehaviorSubject<string> _searches = new(string.Empty);

    /// <summary>The roles the sub-recipes the last move took were in before it: what Undo on the notice puts back.</summary>
    private IReadOnlyList<SubRecipeMove> _moveUndo = [];

    /// <param name="host">The screen, which the list asks for the sub-recipe its form shows, and what to do to it.</param>
    /// <param name="roles">The roles as the screen last loaded them, which are the list's folders.</param>
    /// <param name="queries">What the list reads: the Made categories, for Make In-House Ingredient.</param>
    /// <param name="editor">What the list does to the sub-recipes: moves, renames, made ingredients.</param>
    /// <param name="roleEditor">What the list does to the roles, its folders.</param>
    public SubRecipesList(
        ISubRecipesListHost host,
        ObservableCollection<SubRecipeRole> roles,
        ISubRecipeQueries queries,
        ISubRecipeEditor editor,
        ISubRecipeRoleEditor roleEditor,
        IViewStateStore viewStateStore)
    {
        _host = host;
        _roles = roles;
        _inHouse = new InHouseIngredientMaker(host, queries, editor);
        _editor = editor;
        _roleEditor = roleEditor;

        SubRecipeTree = NewTree(viewStateStore, out _closedFoldersWriter);

        _rowCache.Connect()
            .SortAndBind(out _rows, ByName)
            .Subscribe();

        // The list's own filter, as Raw Materials and Products filter theirs: by name, ignoring case.
        var nameFilter = _searches
            .Select(text => text.Trim())
            .DistinctUntilChanged()
            .Select(text => (Func<StandaloneSubRecipeRow, bool>)(r => text.Length == 0 || r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)));

        // The list's tree follows the rows it shows once each change has reached them (a sub-recipe added, removed,
        // renamed, moved or filtered out) and the roles (one added, renamed, reordered or deleted).
        _rowCache.Connect()
            .Filter(nameFilter)
            .SortAndBind(out _visibleRows, ByName)
            .Subscribe(_ => RefreshTree());

        // Through PropertyChanged, which a role added, removed or replaced raises too, for the reason
        // RecordScreenState.WatchForSave gives.
        ((INotifyPropertyChanged)roles).PropertyChanged += (_, _) => RefreshTree();

        // The search decides whether empty folders show, even when it leaves the same sub-recipes showing (SearchText).
        RefreshTree();

        MoveSubRecipesCommand = new ScreenCommand<IReadOnlyList<SubRecipeMove>>(
            moves => host.RunSafelyAsync(() => MoveSubRecipesAsync(moves, isUndo: false)));
        UndoMoveCommand = new ScreenCommand(() => host.RunSafelyAsync(() => MoveSubRecipesAsync(_moveUndo, isUndo: true)), () => MoveNotice is not null);
        NewSubRecipeInCommand = new ScreenCommand<SubRecipeFolderNode?>(folder => host.AfterUnsavedChangesAsync(() => NewInList(
            SubRecipeTree.RoleIdOf(folder ?? SelectedTreeNode) is { } roleId ? _roles.FirstOrDefault(r => r.Id == roleId) : null)));
        RenameSubRecipeCommand = ScreenCommand.Of<SubRecipeLeafNode>(BeginRenameSubRecipe);
        DeleteSubRecipeCommand = new ScreenCommand<SubRecipeLeafNode>(leaf => host.DeleteAsync(leaf.Row));
        MakeInHouseIngredientCommand = new ScreenCommand<SubRecipeLeafNode>(leaf => host.RunSafelyAsync(() => _inHouse.MakeFromMenuAsync(leaf.Row)));
        NewRoleCommand = ScreenCommand.Of(BeginNewFolder);
        RenameRoleCommand = ScreenCommand.Of<SubRecipeFolderNode>(BeginRenameRole);
        DeleteRoleCommand = new ScreenCommand<SubRecipeFolderNode>(DeleteRoleAsync);
        ExpandAllCommand = ScreenCommand.Of(SubRecipeTree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(SubRecipeTree.CollapseAll);
    }

    /// <summary>The order the rows are listed in, by name.</summary>
    private static readonly SortExpressionComparer<StandaloneSubRecipeRow> ByName = SortExpressionComparer<StandaloneSubRecipeRow>.Ascending(r => r.Name);

    /// <summary>
    /// The list's tree, its folders open as they were left last time, a folder new since included, and what writes the ones
    /// closed for next time (FolderStateWriter), as on Raw Materials; Dispose writes any change still waiting. As read, so
    /// nothing is written until a folder is opened or closed: the folders aren't made until the roles are loaded.
    /// </summary>
    private static SubRecipeTree NewTree(IViewStateStore viewStateStore, out FolderStateWriter closedFoldersWriter)
    {
        var tree = new SubRecipeTree(FolderMemory.Read(viewStateStore, ClosedFoldersKey));
        closedFoldersWriter = new FolderStateWriter(viewStateStore, ClosedFoldersKey, tree.ExpansionChanged, tree.ClosedFolderKeys);
        return tree;
    }

    /// <summary>Every standalone sub-recipe, whatever the list is filtered to.</summary>
    public ReadOnlyObservableCollection<StandaloneSubRecipeRow> Rows => _rows;

    /// <summary>The sub-recipes the list shows: those whose name matches SearchText.</summary>
    public ReadOnlyObservableCollection<StandaloneSubRecipeRow> VisibleRows => _visibleRows;

    /// <summary>The list's tree (SubRecipesListCard draws it): VisibleRows filed in a folder for their role.</summary>
    public SubRecipeTree SubRecipeTree { get; }

    private string _searchText = string.Empty;
    /// <summary>
    /// What's typed into the list's search: the sub-recipes whose name holds it show. It decides whether empty folders
    /// show too, even when it leaves the same sub-recipes showing, and a name being typed into a row is given up first,
    /// since the search may hide the row.
    /// </summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value))
            {
                _searches.OnNext(value);
                CancelTreeName();
                RefreshTree();
            }
        }
    }

    /// <summary>The sub-recipes picked in the list, in the order they were picked.</summary>
    public IReadOnlyList<SubRecipeLeafNode> SelectedTreeSubRecipes => [.. SelectedTreeNodes.OfType<SubRecipeLeafNode>().Where(l => !l.IsNew)];

    /// <summary>Gives sub-recipes another role, saved at once: a drag in the list, or its menu's Move To.</summary>
    public ScreenCommand<IReadOnlyList<SubRecipeMove>> MoveSubRecipesCommand { get; }

    /// <summary>Puts back the roles the last move took the sub-recipes from (the notice bar's Undo).</summary>
    public ScreenCommand UndoMoveCommand { get; }

    /// <summary>
    /// The list's New … Here: a new sub-recipe in the folder's role; with no folder (its toolbar or empty space), in the
    /// picked row's (<see cref="SubRecipeTree.RoleIdOf"/>). Like New, it adds its row for its name to be typed (TreeNameEdit).
    /// </summary>
    public ScreenCommand<SubRecipeFolderNode?> NewSubRecipeInCommand { get; }

    /// <summary>The list's Rename: the sub-recipe's name becomes a box to type into, in place, and the name typed is saved at once.</summary>
    public ScreenCommand<SubRecipeLeafNode> RenameSubRecipeCommand { get; }

    /// <summary>The list's Delete, as the header's: asks first.</summary>
    public ScreenCommand<SubRecipeLeafNode> DeleteSubRecipeCommand { get; }

    /// <summary>
    /// Make In-House Ingredient on a recipe of the list: asks for the made ingredient's name, Made category and weight loss,
    /// then adds that ingredient, made from the recipe, at once (InHouseIngredientMaker). The recipe stays as it is.
    /// </summary>
    public ScreenCommand<SubRecipeLeafNode> MakeInHouseIngredientCommand { get; }

    /// <summary>Make In-House Ingredient's prompt, which the page answers (InHouseIngredientMaker.Prompt).</summary>
    public Interaction<ChoicePromptRequest, ChoicePromptResult?> PromptForMadeIngredient => _inHouse.Prompt;

    /// <summary>Make In-House Ingredient on <paramref name="row"/> from a form's header or Save (InHouseIngredientMaker.MakeAsync).</summary>
    internal Task<int?> MakeInHouseIngredientAsync(StandaloneSubRecipeRow row, int? categoryId = null) => _inHouse.MakeAsync(row, categoryId);

    /// <summary>
    /// The list's New Folder: a "New folder" row for its name to be typed into (TreeNameEdit), and the name typed adds a
    /// role after the others, as Settings → Recipe Roles adds one.
    /// </summary>
    public ScreenCommand NewRoleCommand { get; }

    /// <summary>The list's Rename Role, typed in place, which keeps the role's place and whether products own it.</summary>
    public ScreenCommand<SubRecipeFolderNode> RenameRoleCommand { get; }

    /// <summary>The list's Delete Role, offered only for a role no sub-recipe in the list is in, and never the Packaging role.</summary>
    public ScreenCommand<SubRecipeFolderNode> DeleteRoleCommand { get; }

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    /// <summary>The sub-recipes as a load read them, merged into the list: rows whose values haven't changed stay as they are.</summary>
    public void TakeRows(IEnumerable<StandaloneSubRecipeRow> rows) => _rowCache.MergeFrom(rows);

    private void RefreshTree()
    {
        // The tree drops a row from its selection as the row leaves its folder, which is no pick of the user's: with
        // several picked, the first left would otherwise become SelectedTreeNode, and its sub-recipe the one picked.
        ListSelection.Quietly(() => SubRecipeTree.Refresh(_roles, VisibleRows, isFiltered: SearchText.Trim().Length > 0));

        // A folder picked stays picked. Otherwise the row goes back to the sub-recipe picked: one moved to another folder
        // leaves the tree's selection as it goes, and one a search hid gets its row back when the search ends.
        if (SelectedTreeNode is not SubRecipeFolderNode)
        {
            SyncTreeSelection();
        }
    }

    protected override object? ShowingRow => _host.SelectedRow is { } row ? SubRecipeTree.Find(row.Id) : SubRecipeTree.PendingSubRecipe;

    protected override string PickedRecordsProperty => nameof(SelectedTreeSubRecipes);

    // A sub-recipe's row picks it; the new sub-recipe's row is the form's already.
    protected override void PickRowFromList(object row)
    {
        if (row is SubRecipeLeafNode { IsNew: false } leaf && leaf.Row.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(leaf.Row);
        }
    }

    /// <summary>A row double-clicked: a sub-recipe's shows in a tab that stays, as a file double-clicked does in Visual Studio Code.</summary>
    public void KeepOpen(SubRecipeTreeNode node)
    {
        if (node is SubRecipeLeafNode { IsNew: false } leaf)
        {
            _host.KeepOpen(leaf.Row);
        }
    }

    /// <summary>
    /// Saves <paramref name="moves"/> and files the sub-recipes in their new folders. On a form holding one, the Role
    /// picker follows, and every undo step takes the new role as given, so no undo puts the old one back for a Save to
    /// write; whatever else is typed there stays unsaved.
    /// </summary>
    private async Task MoveSubRecipesAsync(IReadOnlyList<SubRecipeMove> moves, bool isUndo)
    {
        if (moves.Count == 0)
        {
            return;
        }

        // Where each is now, which Undo puts back, and the rows picked, which the tree drops as they move.
        var undo = moves
            .Select(m => _rowCache.Lookup(m.SubRecipeId))
            .Where(found => found.HasValue)
            .Select(found => new SubRecipeMove(found.Value.Id, found.Value.SubRecipe.RoleId))
            .ToList();
        var picked = SelectedTreeNodes.ToList();

        var ids = moves.Select(m => m.SubRecipeId).ToList();
        await _editor.MoveAsync(moves, _host.SavedVersionsFor(ids), CancellationToken.None);

        // The load only re-points each form's selection at the fresh copy: with something typed, a form isn't loaded again.
        await _host.LoadAfterSavingAsync(ids);
        _host.Moved(moves);

        // Picks again the rows the tree dropped from its selection as they moved.
        ListSelection.Restore(picked, r => r is not SubRecipeLeafNode leaf || SubRecipeTree.Find(leaf.Row.Id) == leaf);

        _moveUndo = isUndo ? [] : undo;
        MoveNotice = isUndo ? null : MoveNoticeFor(moves);
    }

    /// <summary>
    /// What the notice bar says a move did: "Moved Ube Halaya to Filling", "Moved 3 sub-recipes to Filling", or, for
    /// sub-recipes given different roles, "Moved 3 sub-recipes".
    /// </summary>
    private string MoveNoticeFor(IReadOnlyList<SubRecipeMove> moves)
    {
        var what = moves.Count == 1 && _rowCache.Lookup(moves[0].SubRecipeId) is { HasValue: true } one ? one.Value.Name : $"{moves.Count} sub-recipes";
        var roleId = moves[0].RoleId;
        return moves.All(m => m.RoleId == roleId) && _roles.FirstOrDefault(r => r.Id == roleId) is { } role
            ? $"Moved {what} to {role.Name}"
            : $"Moved {what}";
    }

    /// <summary>
    /// The menu a right-click opens on the list (SubRecipesListCard): on <paramref name="node"/>'s row, which the list
    /// picks first (keeping the rows picked with it, when it was one of them), or on the list's empty space when it's null.
    /// A sub-recipe's menu covers every sub-recipe picked with it.
    /// </summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(SubRecipeTreeNode? node) => node switch
    {
        SubRecipeLeafNode { IsNew: true } or SubRecipeFolderNode { IsNewFolder: true } => [],
        SubRecipeLeafNode leaf => SubRecipesMenu(SelectedTreeSubRecipes is var picked && picked.Contains(leaf) ? picked : [leaf]),
        SubRecipeFolderNode folder => FolderMenu(folder),
        _ => EmptySpaceMenu(),
    };

    /// <summary>
    /// The item a key runs with the one row picked, as that row's menu shows the key beside it (F2, Del); null when the
    /// menu has none, or when several rows are picked.
    /// </summary>
    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [SubRecipeTreeNode node]
            ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled)
            : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or SubRecipeTreeNode ? TreeMenuFor(node as SubRecipeTreeNode) : [];

    /// <summary>Only sub-recipes can be dragged, one or several: the folders are the roles, in their own order.</summary>
    bool IListTreeScreen.CanDrag(object node) => node is SubRecipeLeafNode { IsNew: false };

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => DropMoves(nodes, target).Count > 0;

    async Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target)
    {
        var moves = DropMoves(nodes, target);
        if (moves.Count == 0 || !MoveSubRecipesCommand.CanExecute(moves))
        {
            return null;
        }

        await MoveSubRecipesCommand.ExecuteAsync(moves);
        return SubRecipeTree.Find(moves[0].SubRecipeId);
    }

    /// <summary>What dropping <paramref name="nodes"/> on <paramref name="target"/> would do (SubRecipeTree.MovesTo): none unless every one is a record.</summary>
    private static IReadOnlyList<SubRecipeMove> DropMoves(IEnumerable<object> nodes, object? target) =>
        nodes.ToList() is { Count: > 0 } dragging && dragging.All(node => node is SubRecipeLeafNode)
            ? SubRecipeTree.MovesTo(target as SubRecipeTreeNode, dragging.Cast<SubRecipeLeafNode>().Select(leaf => leaf.SubRecipe))
            : [];

    private List<TreeMenuItem> SubRecipesMenu(IReadOnlyList<SubRecipeLeafNode> leaves)
    {
        var subRecipes = leaves.Select(l => l.SubRecipe).ToList();
        var isOne = subRecipes.Count == 1;
        List<TreeMenuItem> items = [];

        // Only recipes move, among the recipe roles: every packaging set is in the one Packaging role, and a set picked
        // with recipes has no role it could share with them.
        if (!subRecipes.Any(SubRecipeTree.IsPackagingSet))
        {
            List<TreeMenuItem> roles =
            [
                .. _roles.Where(r => !r.IsPackaging).Select(r =>
                {
                    var moves = SubRecipeTree.MovesTo(r, subRecipes);
                    return new TreeMenuItem(r.Name, MoveSubRecipesCommand, moves) { IsEnabled = moves.Count > 0 };
                }),
            ];
            items.Add(new($"Move {(isOne ? string.Empty : $"{subRecipes.Count} Sub-Recipes ")}to")
            {
                Icon = AppIcon.Move,
                Items = roles,
                IsEnabled = roles.Any(r => r.IsEnabled),
            });
        }

        if (isOne)
        {
            var leaf = leaves[0];
            if (items.Count > 0)
            {
                items.Add(TreeMenuItem.Separator);
            }

            items.Add(new("Rename", RenameSubRecipeCommand, leaf) { Gesture = "F2", Icon = AppIcon.Rename });

            // A made ingredient can be made from a recipe; a packaging set's lines are packaging.
            if (!SubRecipeTree.IsPackagingSet(leaf.SubRecipe))
            {
                items.Add(new("Make In-House Ingredient…", MakeInHouseIngredientCommand, leaf) { Icon = AppIcon.InHouse });
            }

            items.AddRange([TreeMenuItem.Separator, new("Delete", DeleteSubRecipeCommand, leaf) { Gesture = "Del", Icon = AppIcon.Delete }]);
        }

        return items;
    }

    private List<TreeMenuItem> FolderMenu(SubRecipeFolderNode folder)
    {
        List<TreeMenuItem> items =
        [
            new(folder.IsPackaging ? "New Packaging Set Here" : "New Sub-Recipe Here", NewSubRecipeInCommand, folder) { Icon = AppIcon.Add },
            TreeMenuItem.Separator,
            new("New Folder", NewRoleCommand) { Icon = AppIcon.NewFolder },
            new("Rename Role", RenameRoleCommand, folder) { Gesture = "F2", Icon = AppIcon.Rename },
        ];

        // The Packaging role is never deleted, so it isn't offered. Every sub-recipe in it counts, not just a search's
        // matches: the database won't delete a role anything is in.
        if (!folder.IsPackaging)
        {
            var holds = Rows.Count(r => r.SubRecipe.RoleId == folder.RoleId);
            items.Add(new(holds == 0 ? "Delete Role" : $"Delete Role (holds {holds})", DeleteRoleCommand, folder)
            {
                Gesture = "Del",
                Icon = AppIcon.Delete,
                IsEnabled = holds == 0,
            });
        }

        items.AddRange([TreeMenuItem.Separator, new("Expand All", ExpandAllCommand), new("Collapse All", CollapseAllCommand)]);
        return items;
    }

    private List<TreeMenuItem> EmptySpaceMenu() =>
    [
        new("New Sub-Recipe", NewSubRecipeInCommand) { Icon = AppIcon.Add },
        new("New Folder", NewRoleCommand) { Icon = AppIcon.NewFolder },
        TreeMenuItem.Separator,
        new("Expand All", ExpandAllCommand),
        new("Collapse All", CollapseAllCommand),
    ];

    /// <summary>
    /// The list's Rename: the sub-recipe's name becomes a box to type into, in place (TreeNameEdit), and the name typed
    /// is saved at once (<see cref="RenameSubRecipeToAsync"/>).
    /// </summary>
    private void BeginRenameSubRecipe(SubRecipeLeafNode leaf)
    {
        if (leaf.IsNew)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(leaf, leaf.Row.Name);
    }

    /// <summary>
    /// The list's Rename Role: the folder's name becomes a box to type into, in place, and the name typed renames the role
    /// (<see cref="RenameRoleToAsync"/>), keeping its place and whether products own it.
    /// </summary>
    private void BeginRenameRole(SubRecipeFolderNode folder)
    {
        if (_roles.FirstOrDefault(r => r.Id == folder.RoleId) is not { } role)
        {
            return;
        }

        CancelTreeName();
        ListNaming.Start(folder, role.Name, RoleHint);
    }

    /// <summary>
    /// The list's New Folder: a "New folder" row after the roles, picked, with its name ready to be typed, as in a file
    /// explorer; the name typed adds a role (<see cref="RecordList.CommitTreeNameAsync"/>). The search is cleared first, so
    /// the row shows.
    /// </summary>
    private void BeginNewFolder() => BeginNewFolderWith(SubRecipeFolderNode.NewFolderTitle);

    private void BeginNewFolderWith(string text)
    {
        CancelTreeName();
        SearchText = string.Empty;
        ListNaming.Start(SubRecipeTree.BeginNewFolder(), text, RoleHint);
    }

    /// <summary>
    /// New and New … Here: a fresh form for a new sub-recipe (<see cref="ISubRecipesListHost.StartNew"/>), and its row
    /// in its role's folder, picked, with its name ready to be typed, as a new file in a file explorer. The name typed goes
    /// into the form (<see cref="RecordList.CommitTreeNameAsync"/>), and the row stays until Save files the sub-recipe or
    /// the form leaves it. The search is cleared first, so the row shows. With no role to put it in (none yet), the form
    /// starts as before.
    /// </summary>
    public void NewInList(SubRecipeRole? role = null)
    {
        CancelTreeName();
        SearchText = string.Empty;
        _host.StartNew(role);
        if (_host.EditingRole is not { } inRole)
        {
            return;
        }

        var title = inRole.IsPackaging ? "New packaging set" : "New sub-recipe";
        if (SubRecipeTree.BeginNewSubRecipe(new SubRecipe { Name = title, RoleId = inRole.Id, Role = inRole }) is { } row)
        {
            ListNaming.Start(row, title);
        }
    }

    /// <summary>
    /// Takes the new sub-recipe's row out of the list (<see cref="NewInList"/>), and the rows picked, and stops the naming
    /// in it: the form no longer shows the new sub-recipe, or it's saved and has a row of its own. The form is left as it is.
    /// </summary>
    public override void EndNewRow() => ListNaming.EndNewRow(SubRecipeTree.PendingSubRecipe, SubRecipeTree.EndNewSubRecipe);

    /// <summary>Whether a row of the list is a new sub-recipe's or a new folder's, still to be named.</summary>
    protected override bool IsNewRow(object node) => node is SubRecipeLeafNode { IsNew: true } or SubRecipeFolderNode { IsNewFolder: true };

    /// <summary>
    /// What a name typed into the list's box does (<see cref="RecordList.CommitTreeNameAsync"/>), once it's taken for one. A
    /// sub-recipe's or a role's is renamed at once; a new folder's adds a role after the others, or picks the one of that
    /// name already; a new sub-recipe's goes into the form, as typed there, and its row takes it: it needs a line before
    /// Save can file it.
    /// </summary>
    protected override async Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text)
    {
        switch (edit.Node)
        {
            case SubRecipeLeafNode { IsNew: true } row:
                NameNewSubRecipe(row, name);
                break;

            case SubRecipeLeafNode leaf:
                await _host.RunSafelyAsync(() => RenameSubRecipeToAsync(leaf.Row, name));
                if (_host.ErrorMessage is not null && SubRecipeTree.Find(leaf.Row.Id) is { } stillListed)
                {
                    ListNaming.Edit = edit with { Node = stillListed, InitialText = text };
                }

                break;

            case SubRecipeFolderNode { IsNewFolder: true } folder:
                ListNaming.EndNewRow(folder, SubRecipeTree.EndNewFolder);
                await _host.RunSafelyAsync(() => AddRoleAsync(name));
                if (_host.ErrorMessage is not null)
                {
                    BeginNewFolderWith(text);
                }

                break;

            case SubRecipeFolderNode folder:
                await _host.RunSafelyAsync(() => RenameRoleToAsync(folder, name));
                if (_host.ErrorMessage is not null && _roles.Any(r => r.Id == folder.RoleId))
                {
                    ListNaming.Edit = edit with { InitialText = text };
                }

                break;
        }
    }

    /// <summary>
    /// What Esc does to the row named (<see cref="RecordList.CancelTreeName"/>), once its box is closed: a new sub-recipe's
    /// or folder's row goes, with nothing saved. The form stays on the new sub-recipe, blank, as New leaves it.
    /// </summary>
    protected override void TreeNameCancelled(object node)
    {
        switch (node)
        {
            case SubRecipeLeafNode { IsNew: true }:
                EndNewRow();
                _host.ClearNewName();
                break;
            case SubRecipeFolderNode { IsNewFolder: true } folder:
                ListNaming.EndNewRow(folder, SubRecipeTree.EndNewFolder);
                break;
        }
    }

    /// <summary>
    /// The name typed into a new sub-recipe's row: it goes into the form, as typed there (an undo step, which Save is
    /// offered for), and the row takes it, until Save files the sub-recipe or the form leaves it.
    /// </summary>
    private void NameNewSubRecipe(SubRecipeLeafNode row, string name)
    {
        _host.NameNew(name);
        var subRecipe = row.SubRecipe;
        row.Row = new StandaloneSubRecipeRow(new SubRecipe { Name = name, RoleId = subRecipe.RoleId, Role = subRecipe.Role }, []);
    }

    /// <summary>
    /// Saves <paramref name="name"/> as the sub-recipe's at once. On a form holding it, the title and the name box take
    /// it, and the form's undo steps take it as given, as a move gives them its role: whatever else is typed there stays to
    /// be saved, and no undo brings the old name back for a Save to write.
    /// </summary>
    private async Task RenameSubRecipeToAsync(StandaloneSubRecipeRow row, string name)
    {
        await _editor.RenameAsync(row.Id, name, _host.SavedVersionsFor([row.Id]), CancellationToken.None);
        await _host.LoadAfterSavingAsync([row.Id]);
        _host.Renamed(row.Id, name);
    }

    /// <summary>
    /// Adds a role named <paramref name="name"/> after the others, then picks its folder. A name that's a role already picks
    /// that one's folder instead. A name refused shows why.
    /// </summary>
    private async Task AddRoleAsync(string name)
    {
        var role = _roles.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
        if (role is null)
        {
            // A name the roles can't take is refused with why; the copy read back is found by the id it was saved with.
            var added = await _roleEditor.AddAsync(name, CancellationToken.None);
            await _host.LoadAsync();
            role = _roles.FirstOrDefault(r => r.Id == added.Id);
        }

        if (role is not null && SubRecipeTree.Folder(role.Id) is { } folder && SubRecipeTree.Roots.Contains(folder))
        {
            SelectedTreeNode = folder;
        }
    }

    /// <summary>Renames the folder's role to <paramref name="name"/>, keeping its place and whether products own it. A name refused shows why.</summary>
    private async Task RenameRoleToAsync(SubRecipeFolderNode folder, string name)
    {
        if (_roles.FirstOrDefault(r => r.Id == folder.RoleId) is not { } role)
        {
            return;
        }

        // Everything is read again, the sub-recipes with it, which carry their role's name. The Role picker keeps the
        // role it holds (the screen's LoadCommand), under its new name. A name the roles can't take is refused with why.
        await _roleEditor.RenameAsync(role, name, CancellationToken.None);
        await _host.LoadAsync();
    }

    /// <summary>
    /// The list's Delete Role, once it's confirmed: only for a role no sub-recipe in the list is in, and never the
    /// Packaging role. The menu greys it out, or leaves it out, otherwise. A role a product's own sub-recipe is in, which
    /// the list doesn't show, is refused by the database, and the screen says so.
    /// </summary>
    private Task DeleteRoleAsync(SubRecipeFolderNode folder)
    {
        if (_roles.FirstOrDefault(r => r.Id == folder.RoleId) is not { } role
            || role.IsPackaging
            || Rows.Any(r => r.SubRecipe.RoleId == role.Id))
        {
            return Task.CompletedTask;
        }

        return _host.RunWithConfirmationAsync(
            $"Delete the '{role.Name}' role? It holds no sub-recipes here. This can't be undone.",
            async () =>
            {
                await _roleEditor.DeleteAsync(role.Id, CancellationToken.None);

                // A new sub-recipe's form may have had it picked: the undo steps forget it, so none puts back a role
                // there's no longer any of to save.
                await _host.LoadAsync();
                _host.RoleDeleted(role.Id);
            });
    }

    public void Dispose()
    {
        // A change still settling when the app closes is written now, rather than lost.
        _closedFoldersWriter.Dispose();
        SubRecipeTree.Dispose();
        _rowCache.Dispose();
        _searches.Dispose();
    }
}
