using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Groups;

/// <summary>A group's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record GroupFormSnapshot(int EditingId, string Name, int Order, int? UseByHours) : IFormSnapshot<GroupFormSnapshot>
{
    public bool ShowsSameAs(GroupFormSnapshot other) => this == other;
}

/// <summary>
/// One tab of the Groups view: a group's form (its name, its order on a weighing sheet and among a mix's packs, and how
/// long its packs keep), with its undo, Save and Delete. As TinapayanRMS's record forms (RecordScreenState), with the
/// WPF app's Groups screen's fields and wording. A group's form holds no more than its row, so picking one fills it at
/// once, with nothing read. A Save is refused over a save made since the form opened the group (its Version, xmin).
/// </summary>
public sealed class GroupForm : RecordScreenState<GroupFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    private const string NewTitle = "New group";

    private readonly GroupsState _view;
    private readonly IComponentGroupRepository _groups;

    internal GroupForm(GroupsState view, IComponentGroupRepository groups, ILogger logger)
        : base(logger)
    {
        _view = view;
        _groups = groups;

        // Save offers itself only when the form holds something the saved group doesn't, re-read on every change, so a
        // Save button still disabled under the cursor never swallows the click that enables it.
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle) or nameof(RecordId)))
            {
                History.RefreshDirty();
            }
        };

        // The tab follows whether there's anything to save (its dot).
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };

        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(SelectedRow!, this), () => SelectedRow is not null);
        ClearForm();
    }

    /// <summary>The view this form is a tab of: its list, where the form's group is picked, and the load.</summary>
    public GroupsState View => _view;

    private int _editingId;
    /// <summary>The group the form holds: 0 for a new one, not saved yet.</summary>
    public int EditingId
    {
        get => _editingId;
        private set
        {
            if (RaiseAndSetIfChanged(ref _editingId, value))
            {
                RaisePropertyChanged(nameof(RecordId));
            }
        }
    }

    /// <summary>ITabForm: the group the tab is for, as its tab and its address know it.</summary>
    public int RecordId => SelectedRow?.Id ?? EditingId;

    /// <summary>ITabForm: the name on the tab, the header's.</summary>
    public string TabTitle => HeaderTitle;

    private ComponentGroup? _selectedRow;
    /// <summary>The saved group the form is for: <see cref="Pick"/> loads it, a load points it at its fresh copy, New clears it.</summary>
    public ComponentGroup? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedRow, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                _view.FormShowsAnother(this, value is not null);
            }
        }
    }

    private string _headerTitle = NewTitle;
    /// <summary>The saved name of the group the form shows, or "New group".</summary>
    public string HeaderTitle
    {
        get => _headerTitle;
        private set
        {
            if (RaiseAndSetIfChanged(ref _headerTitle, value))
            {
                RaisePropertyChanged(nameof(TabTitle));
            }
        }
    }

    private string _editingName = string.Empty;
    /// <summary>The group's name, unique ignoring case.</summary>
    public string EditingName
    {
        get => _editingName;
        set => RaiseAndSetIfChanged(ref _editingName, value);
    }

    private int _editingOrder;
    /// <summary>Its place on a weighing sheet and among a mix's packs: the lowest first.</summary>
    public int EditingOrder
    {
        get => _editingOrder;
        set => RaiseAndSetIfChanged(ref _editingOrder, value);
    }

    private int? _editingUseByHours;
    /// <summary>How many hours its packs keep once weighed; empty for packs that keep.</summary>
    public int? EditingUseByHours
    {
        get => _editingUseByHours;
        set => RaiseAndSetIfChanged(ref _editingUseByHours, value);
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    /// <summary>The user picks <paramref name="group"/> (a list's row, an address): it fills the form, unless it's the one showing.</summary>
    public void Pick(ComponentGroup? group)
    {
        if (group?.Id != SelectedRow?.Id || group is null)
        {
            SelectedRow = group;
            LoadIntoForm(group);
        }
    }

    /// <summary>What the form was showing as the view's load set out, and what the load found.</summary>
    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        /// <summary>A new group with nothing typed: it takes the order after the groups the load reads, as no change of the user's.</summary>
        public bool WasBlankNew { get; init; }

        /// <summary>The group showing was saved since the form took it, with nothing typed: it's put in the form again.</summary>
        public bool SavedSince { get; set; }
    }

    /// <summary>The view's load sets out: what the form shows now, by id.</summary>
    internal Load BeginLoad() => new() { SelectedId = SelectedRow?.Id, WasBlankNew = EditingId == 0 && !History.IsDirty };

    /// <summary>
    /// The view's load, its list merged already: the form points at the group's fresh copy, what's typed left as it is. Run
    /// within the form's own refresh, so nothing it writes is the user's.
    /// </summary>
    internal void TakeLoad(Load load)
    {
        SelectedRow = _view.List.Rows.FirstOrDefault(g => g.Id == load.SelectedId);
        if (load.WasBlankNew)
        {
            EditingOrder = NextOrder();
        }

        load.SavedSince = FollowSavedVersion(SelectedRow is { } showing && showing.Id == EditingId ? showing.Version : SavedVersion);
    }

    /// <summary>The view's load is merged: a group saved since, with nothing typed, fills the form again.</summary>
    internal void EndLoad(Load load)
    {
        // The order a blank new group took from the load is what Save measures against: it's nothing to save.
        if (load.WasBlankNew)
        {
            History.Rebase((settled, now) => settled with { Order = now.Order });
        }

        if (load.SavedSince && SelectedRow is { } savedAgain)
        {
            LoadIntoForm(savedAgain);
        }

        OpenRecordAskedFor();
    }

    /// <summary>New, from the list or the view: a blank group after the others, in this form.</summary>
    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    /// <summary>The name typed into the new group's row in the list goes into the form, as typed there: one undo step.</summary>
    internal void NameNew(string name) => AsUndoStep(() => EditingName = name);

    /// <summary>The new group's row went with Esc: the name the form was given goes too, as no edit of the user's.</summary>
    internal void ClearNewName() => EditingName = string.Empty;

    /// <summary>The group the form shows was renamed in the list, saved: the form and its undo steps take the name as given.</summary>
    internal void TakeRename(string name)
    {
        HeaderTitle = name;
        EditingName = name;
        History.RewriteAll(snapshot => snapshot with { Name = name });
    }

    /// <summary>Save: the group as typed, refused over a save since the form opened it.</summary>
    private async Task SaveAsync()
    {
        var group = new ComponentGroup
        {
            Id = EditingId,
            Name = EditingName.Trim(),
            SortOrder = EditingOrder,
            UseByHours = EditingUseByHours,
            Version = SavedVersionToSend ?? 0,
        };
        var id = await _groups.SaveAsync(group, CancellationToken.None);

        // The list picks up the new name and order; then the form shows what was saved.
        await LoadCommand.ExecuteAsync();
        var saved = _view.List.Rows.FirstOrDefault(g => g.Id == id);
        SelectedRow = saved;
        LoadIntoForm(saved);
        SuccessMessage = $"{group.Name} was saved.";
    }

    /// <summary>A blank group, after the others in the list, measured against itself so nothing is offered until it's filled in.</summary>
    private void ClearForm()
    {
        if (_view.Form == this)
        {
            _view.List.EndNewRow();
        }

        History.Clear();
        SelectedRow = null;
        FormVersion++;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        EditingName = string.Empty;
        EditingOrder = NextOrder();
        EditingUseByHours = null;
        History.MarkClean();
    }

    /// <summary>The order after the last group's, as the WPF app gave a new one: 1 with none.</summary>
    private int NextOrder() => _view.List.Rows.Count == 0 ? 1 : _view.List.Rows.Max(g => g.SortOrder) + 1;

    /// <summary>The group <paramref name="group"/> into the form, as saved; nothing picked clears it.</summary>
    private void LoadIntoForm(ComponentGroup? group)
    {
        if (group is null)
        {
            ClearForm();
            return;
        }

        History.Clear();
        if (group.Id != EditingId)
        {
            FormVersion++;
        }

        EditingId = group.Id;
        SavedVersion = group.Version;
        HeaderTitle = group.Name;
        EditingName = group.Name;
        EditingOrder = group.SortOrder;
        EditingUseByHours = group.UseByHours;
        History.MarkClean();
    }

    protected override GroupFormSnapshot CaptureSnapshot() => new(EditingId, EditingName, EditingOrder, EditingUseByHours);

    protected override void RestoreSnapshot(GroupFormSnapshot snapshot, GroupFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        EditingName = snapshot.Name;
        EditingOrder = snapshot.Order;
        EditingUseByHours = snapshot.UseByHours;
    }

    protected override string UnsavedChangesName => string.IsNullOrWhiteSpace(EditingName) ? "the new group" : EditingName.Trim();

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        LoadIntoForm(SelectedRow);
        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, g => g.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedRow?.Id;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.FirstOrDefault(g => g.Id == id) is not { } group)
        {
            return false;
        }

        Pick(group);
        return true;
    }

    /// <summary>IRecordScreen, for the Vim command line's <c>:e name</c>: the view opens it, in its tab or the preview tab.</summary>
    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose()
    {
    }
}
