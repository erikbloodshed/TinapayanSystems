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

    void StartNew();

    /// <summary>Deletes a draft, once it's confirmed.</summary>
    Task DeleteAsync(int id);
}

/// <summary>
/// A record view's list of numbered forms (but Purchase Orders', a table: PurchaseOrdersList): searched by number, date or who, filed in a
/// folder for each step, a click opening a form in the preview tab and a double-click in a tab of its own. A form isn't
/// renamed or moved: its number and step are its own. A draft can be deleted from its menu.
/// </summary>
public sealed class FormsList : RecordList, IListTreeScreen
{
    private readonly IFormsListHost _host;
    private readonly string _newTitle;
    private readonly string _draftFolder;

    public FormsList(IFormsListHost host, FormTree tree, string newTitle, string draftFolder)
    {
        _host = host;
        Tree = tree;
        _newTitle = newTitle;
        _draftFolder = draftFolder;
        NewFormCommand = new ScreenCommand(() => host.AfterUnsavedChangesAsync(NewInList));
        DeleteFormCommand = new ScreenCommand<FormLeafNode>(leaf => host.DeleteAsync(leaf.Entry.Id), leaf => leaf.Entry.IsDraft && !leaf.IsNew);
        ExpandAllCommand = ScreenCommand.Of(tree.ExpandAll);
        CollapseAllCommand = ScreenCommand.Of(tree.CollapseAll);
        RefreshTree();
    }

    public FormTree Tree { get; }

    public ScreenCommand NewFormCommand { get; }

    public ScreenCommand<FormLeafNode> DeleteFormCommand { get; }

    public ScreenCommand ExpandAllCommand { get; }

    public ScreenCommand CollapseAllCommand { get; }

    public IReadOnlyList<FormListEntry> VisibleEntries { get; private set; } = [];

    private string _searchText = string.Empty;

    /// <summary>What's typed into the list's search: the forms whose number, date or who holds it show.</summary>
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

    public void RefreshTree()
    {
        var text = SearchText.Trim();
        VisibleEntries = [.. _host.Entries.Where(e => text.Length == 0
            || e.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || e.Caption.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
        ListSelection.Quietly(() => Tree.Refresh(VisibleEntries, isFiltered: text.Length > 0));
        if (SelectedTreeNode is not FormFolderNode)
        {
            SyncTreeSelection();
        }
    }

    /// <summary>New: a fresh form in a tab, and its row first in the drafts' folder until it's saved.</summary>
    public void NewInList()
    {
        SearchText = string.Empty;
        _host.StartNew();
        Tree.BeginNewForm(_newTitle, _draftFolder);
        SyncTreeSelection();
    }

    public void KeepOpen(FormTreeNode node)
    {
        if (node is FormLeafNode { IsNew: false } leaf)
        {
            _host.KeepOpen(leaf.Entry.Id);
        }
    }

    public IReadOnlyList<TreeMenuItem> TreeMenuFor(FormTreeNode? node) => node switch
    {
        FormLeafNode { IsNew: true } => [],
        FormLeafNode leaf => [new("New", NewFormCommand) { Icon = AppIcon.Add }, TreeMenuItem.Separator, new("Delete Draft", DeleteFormCommand, leaf) { Gesture = "Del", Icon = AppIcon.Delete, IsEnabled = leaf.Entry.IsDraft }],
        _ => [new("New", NewFormCommand) { Icon = AppIcon.Add }, TreeMenuItem.Separator, new("Expand All", ExpandAllCommand), new("Collapse All", CollapseAllCommand)],
    };

    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [FormTreeNode node] ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled) : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or FormTreeNode ? TreeMenuFor(node as FormTreeNode) : [];

    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    protected override object? ShowingRow => _host.ShowingId is { } id ? Tree.Find(id) : Tree.PendingForm;

    protected override string PickedRecordsProperty => nameof(SelectedTreeNode);

    protected override void PickRowFromList(object row)
    {
        if (row is FormLeafNode { IsNew: false } leaf && leaf.Entry.Id != _host.ShowingId)
        {
            _host.Pick(leaf.Entry.Id);
        }
    }

    public override void EndNewRow() => Tree.EndNewForm();

    protected override bool IsNewRow(object node) => node is FormLeafNode { IsNew: true };

    // A form is never named in the list.
    protected override Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text) => Task.CompletedTask;

    protected override void TreeNameCancelled(object node)
    {
    }
}
