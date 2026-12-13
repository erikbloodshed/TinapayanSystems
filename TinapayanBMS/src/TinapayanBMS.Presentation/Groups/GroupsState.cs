using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Groups;

/// <summary>
/// The Groups view: the component groups, in their order (<see cref="List"/>), beside a strip of tabs, each a group's
/// form (<see cref="GroupForm"/>, through <see cref="RecordViewState{TForm, TCheck}.Tabs"/>), so several can be open at once, each
/// with its edits and its undo. A group picked in the list opens in the preview tab, which the next pick replaces while
/// it holds nothing unsaved; New starts one there too. As TinapayanRMS's record views, the first of TinapayanBMS's (the
/// port's Phase 4). It opens on a blank new group in the preview tab, as the WPF app's Groups screen opened on New Group.
/// </summary>
public sealed class GroupsState : RecordViewState<GroupForm>, IGroupsListHost
{
    private readonly IComponentGroupRepository _groups;
    private readonly ILogger _logger;

    public GroupsState(IComponentGroupRepository groups, ILogger logger)
        : base(logger)
    {
        _groups = groups;
        _logger = logger;
        List = new GroupsList(this, groups);

        // Runs each time the page opens (ScreenBase), after a sync, and after the forms' own saves. It merges rather than
        // replaces, so each form keeps what's typed while picking up what changed elsewhere. It runs as the form showing
        // does (Runner).
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));

        // Through the list, which adds the new group's row for its name to be typed into, and starts it through the view.
        NewCommand = ScreenCommand.Of(List.NewInList);

        Show(AddTab(isPreview: true));
    }

    /// <summary>The list: the groups in their order, the rows picked, their menus and naming in place.</summary>
    public GroupsList List { get; }

    /// <summary>Reads the groups again, and merges them into the list and every open form.</summary>
    public override ScreenCommand LoadCommand { get; }

    /// <summary>New, from the list, a form or the Vim keys' <c>:new</c>: a blank new group in the preview tab.</summary>
    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override GroupForm NewForm() => new(this, _groups, _logger);

    /// <summary>The groups read again and merged, every form and its selection kept.</summary>
    private async Task LoadAsync()
    {
        var groups = await _groups.GetAllAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();

        // Within every form's refresh at once, so nothing the merge writes is taken for an edit.
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() => List.TakeRows(groups));
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }
        });

        foreach (var (form, load) in loads)
        {
            form.EndLoad(load);
        }

        OpenRecordWaiting();
    }

    /// <summary>A group picked in the list: its tab, or the preview tab.</summary>
    private void OpenFromList(ComponentGroup group, bool keep = false) => OpenInTab(group.Id, keep, form => form.Pick(group));

    /// <summary>
    /// IRecordOpener: the group in the view's address (Back, Forward, Find), shown as a pick in the list shows it. A list
    /// that doesn't hold it yet opens it at the end of the next load, which showing the view runs.
    /// </summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(g => g.Id == id) is not { } group)
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(group);
    }

    /// <summary>The Vim command line's <c>:e name</c>: opens the group the name means best, as an address would.</summary>
    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, g => g.Name, text) is not { } group)
        {
            return false;
        }

        OpenRecord(group.Id);
        return true;
    }

    /// <summary>
    /// Deletes <paramref name="group"/> once it's confirmed, as the WPF app asked: a form's Delete, for its own, or the
    /// list's, for any, asked as <paramref name="asker"/>'s question. The tab holding it closes, as it's gone. Refused while a
    /// mix weighs part of a batch into it.
    /// </summary>
    internal Task DeleteAsync(ComponentGroup group, GroupForm? asker) =>
        DeleteRecordAsync(
            group.Id,
            asker,
            $"Delete the {group.Name} group? Packs already weighed into it keep its name.",
            () => _groups.DeleteAsync(group.Id, CancellationToken.None));

    // What the list asks of the view (IGroupsListHost), on top of what any record view's list asks (RecordViewState).
    ComponentGroup? IGroupsListHost.SelectedRow => Form?.SelectedRow;

    void IGroupsListHost.Pick(ComponentGroup group) => OpenFromList(group);

    void IGroupsListHost.KeepOpen(ComponentGroup group) => OpenFromList(group, keep: true);

    void IGroupsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IGroupsListHost.DeleteAsync(ComponentGroup group) => DeleteAsync(group, Form);

    void IGroupsListHost.NameNew(string name) => Form?.NameNew(name);

    void IGroupsListHost.ClearNewName() => Form?.ClearNewName();

    void IGroupsListHost.Renamed(int id, string name) => Tabs.Holding(id)?.Form.TakeRename(name);
}
