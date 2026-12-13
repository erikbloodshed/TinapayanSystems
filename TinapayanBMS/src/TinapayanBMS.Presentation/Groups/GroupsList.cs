using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Trees;

namespace TinapayanBMS.Presentation.Groups;

/// <summary>
/// What the Groups list asks of its view (GroupsState) on top of what any record view's list asks (IRecordListHost): the
/// group the form showing holds, and what picking, naming and deleting in the list do to the forms.
/// </summary>
public interface IGroupsListHost : IRecordListHost
{
    /// <summary>The saved group the form showing holds; null for a new one, or no form.</summary>
    ComponentGroup? SelectedRow { get; }

    /// <summary>A group picked in the list: its tab, or the preview tab.</summary>
    void Pick(ComponentGroup group);

    /// <summary>A group's row double-clicked: its tab, kept.</summary>
    void KeepOpen(ComponentGroup group);

    /// <summary>New, from the list: a blank new group in the preview tab.</summary>
    void StartNew();

    /// <summary>Deletes a group from its row's menu or Del, once it's confirmed.</summary>
    Task DeleteAsync(ComponentGroup group);

    /// <summary>The name typed into the new group's row: it goes into the form showing, as typed there.</summary>
    void NameNew(string name);

    /// <summary>The new group's row went with Esc: the name the form was given goes too.</summary>
    void ClearNewName();

    /// <summary>A group was renamed in the list, saved: the form holding it takes the name.</summary>
    void Renamed(int id, string name);
}

/// <summary>A row of the Groups list: a saved group, or the new one being named in place.</summary>
public sealed class GroupNode : ListTreeNode
{
    private ComponentGroup _group;

    public GroupNode(ComponentGroup group, bool isNew = false)
    {
        _group = group;
        IsNew = isNew;
    }

    /// <summary>The group the row stands for, its fresh copy after a load.</summary>
    public ComponentGroup Group
    {
        get => _group;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _group, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(UseByText));
            }
        }
    }

    /// <summary>The row of a new group, being named in place, not saved yet.</summary>
    public bool IsNew { get; }

    public override string Title => Group.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"12 h", or "Keeps" for a group whose packs don't run out: shown after the name.</summary>
    public string UseByText => Group.UseByHours is { } hours ? $"{hours} h" : "Keeps";
}

/// <summary>
/// The Groups view's list: the groups in their order, flat, in RMS's folder tree with no folders. A click on a group opens
/// it in the preview tab, a double-click in a tab that stays; F2 renames it in place, saved at once; Del deletes it, after
/// asking; New adds a row to name the new group in, as a file explorer does. Nothing is dragged: a group's place is its
/// Order, on its form.
/// </summary>
public sealed class GroupsList : RecordList, IListTreeScreen
{
    private const string NewTitle = "New group";

    private readonly IGroupsListHost _host;
    private readonly IComponentGroupRepository _groups;
    private readonly TreeLeaves<ComponentGroup, GroupNode> _leaves = new(g => g.Id, g => new GroupNode(g), (node, g) => node.Group = g);
    private IReadOnlyList<ComponentGroup> _rows = [];
    private GroupNode? _pending;

    internal GroupsList(IGroupsListHost host, IComponentGroupRepository groups)
    {
        _host = host;
        _groups = groups;
        NewGroupCommand = ScreenCommand.Of(NewInList);
        RenameGroupCommand = new ScreenCommand<GroupNode>(
            node =>
            {
                ListNaming.Start(node, node.Group.Name);
                return Task.CompletedTask;
            },
            node => !node.IsNew);
        DeleteGroupCommand = new ScreenCommand<GroupNode>(node => _host.DeleteAsync(node.Group), node => !node.IsNew);
    }

    /// <summary>The saved groups, in their order, as the last load read them.</summary>
    public IReadOnlyList<ComponentGroup> Rows => _rows;

    /// <summary>The tree's rows: a row for each group, in order, and the new group's at the end while it's named.</summary>
    public ObservableCollection<GroupNode> Nodes { get; } = [];

    /// <summary>The saved groups' rows picked in the list.</summary>
    public IReadOnlyList<GroupNode> SelectedGroupNodes => [.. SelectedTreeNodes.OfType<GroupNode>().Where(node => !node.IsNew)];

    /// <summary>The list's New: a row to name the new group in, and a blank new group in the preview tab.</summary>
    public ScreenCommand NewGroupCommand { get; }

    /// <summary>A group's Rename (F2): its name typed in place, saved at once.</summary>
    public ScreenCommand<GroupNode> RenameGroupCommand { get; }

    /// <summary>A group's Delete (Del), after asking.</summary>
    public ScreenCommand<GroupNode> DeleteGroupCommand { get; }

    /// <summary>The view's load: the groups as read, in order, each keeping its row, so what's picked stays picked.</summary>
    public void TakeRows(IReadOnlyList<ComponentGroup> groups)
    {
        _rows = groups;
        var picked = SelectedTreeNodes.ToList();
        _leaves.Merge(groups);
        List<GroupNode> nodes = [.. _leaves.RowsOf(groups)];
        if (_pending is not null)
        {
            nodes.Add(_pending);
        }

        ListSelection.Quietly(() =>
        {
            Nodes.MergeFrom(nodes, node => node);
            foreach (var gone in SelectedTreeNodes.Where(node => !Nodes.Contains(node)).ToList())
            {
                SelectedTreeNodes.Remove(gone);
            }
        });
        ListSelection.Restore(picked, node => Nodes.Contains(node));
        RaisePropertyChanged(nameof(Rows));
    }

    /// <summary>A row double-clicked: a group's shows in a tab that stays, as a file double-clicked does in Visual Studio Code.</summary>
    public void KeepOpen(GroupNode node)
    {
        if (!node.IsNew)
        {
            _host.KeepOpen(node.Group);
        }
    }

    /// <summary>New: a row at the end to type the new group's name in, and a blank new group in the preview tab.</summary>
    public void NewInList()
    {
        CancelTreeName();
        _host.StartNew();
        _pending = new GroupNode(new ComponentGroup { Name = NewTitle }, isNew: true);
        Nodes.Add(_pending);
        ListNaming.Start(_pending, NewTitle, "The new group's name: press Enter, then fill in the rest and Save.");
    }

    /// <summary>The menu a right-click opens: on a group's row, or on the list's empty space (null).</summary>
    public IReadOnlyList<TreeMenuItem> TreeMenuFor(GroupNode? node) => node switch
    {
        { IsNew: true } => [],
        { } group =>
        [
            new("Open", ScreenCommand.Of(() => KeepOpen(group))) { Icon = AppIcon.FolderOpen },
            new("Rename", RenameGroupCommand, group) { Gesture = "F2", Icon = AppIcon.Rename },
            TreeMenuItem.Separator,
            new("Delete", DeleteGroupCommand, group) { Gesture = "Del", Icon = AppIcon.Delete },
        ],
        null => [new("New Group", NewGroupCommand) { Icon = AppIcon.Add }],
    };

    /// <summary>The item a key runs with the one row picked (F2, Del); null when the menu has none, or several rows are picked.</summary>
    public TreeMenuItem? TreeShortcut(string gesture) =>
        SelectedTreeNodes is [GroupNode node]
            ? TreeMenuFor(node).FirstOrDefault(item => item.Gesture == gesture && item.IsEnabled)
            : null;

    IReadOnlyList<TreeMenuItem> IListTreeScreen.TreeMenuFor(object? node) => node is null or GroupNode ? TreeMenuFor(node as GroupNode) : [];

    // Nothing is dragged: a group's place in the list is its Order, set on its form.
    bool IListTreeScreen.CanDrag(object node) => false;

    bool IListTreeScreen.CanDrop(IEnumerable<object> nodes, object? target) => false;

    Task<object?> IListTreeScreen.DropAsync(IEnumerable<object> nodes, object? target) => Task.FromResult<object?>(null);

    public override void EndNewRow() => ListNaming.EndNewRow(_pending, () =>
    {
        Nodes.Remove(_pending!);
        _pending = null;
    });

    protected override object? ShowingRow => _host.SelectedRow is { } group ? _leaves.Find(group.Id) : _pending;

    protected override string PickedRecordsProperty => nameof(SelectedGroupNodes);

    // A group's row picks it; the new group's row is the form's already.
    protected override void PickRowFromList(object row)
    {
        if (row is GroupNode { IsNew: false } node && node.Group.Id != _host.SelectedRow?.Id)
        {
            _host.Pick(node.Group);
        }
    }

    protected override bool IsNewRow(object node) => node is GroupNode { IsNew: true };

    /// <summary>
    /// A name typed into the list's box: a new group's goes into the form, as typed there, and its row takes it, until Save
    /// adds the group; a saved group's is saved at once, refused over a save since by a tab holding it with changes.
    /// </summary>
    protected override async Task CommitTreeNameToAsync(TreeNameEdit edit, string name, string text)
    {
        switch (edit.Node)
        {
            case GroupNode { IsNew: true } row:
                _host.NameNew(name);
                row.Group = new ComponentGroup { Name = name };
                break;

            case GroupNode node:
                await _host.RunSafelyAsync(() => RenameAsync(node.Group, name));
                if (_host.ErrorMessage is not null && _leaves.Find(node.Group.Id) is { } stillListed)
                {
                    ListNaming.Edit = edit with { Node = stillListed, InitialText = text };
                }

                break;
        }
    }

    protected override void TreeNameCancelled(object node)
    {
        if (node is GroupNode { IsNew: true })
        {
            EndNewRow();
            _host.ClearNewName();
        }
    }

    private async Task RenameAsync(ComponentGroup group, string name)
    {
        await _groups.RenameAsync(group.Id, name, _host.SavedVersionsFor([group.Id]), CancellationToken.None);
        _host.Renamed(group.Id, name.Trim());
        await _host.LoadAfterSavingAsync([group.Id]);
    }
}
