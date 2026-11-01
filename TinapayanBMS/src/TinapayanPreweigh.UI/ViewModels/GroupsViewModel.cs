using System.Collections.ObjectModel;
using System.Reactive.Linq;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.Domain.Entities;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The Groups screen: the component groups a mix's batch is divided into (name, order, how long their packs keep). Which
/// ingredient goes in which, and how much of it, is each mix's own, on the Mixes screen; the first group in order is where
/// an ingredient goes until its mix is divided.
/// </summary>
public sealed class GroupsViewModel : ViewModelBase, IRecordScreen, IOpenByName
{
    private readonly IComponentGroupRepository _groupRepository;

    private IReadOnlyList<ComponentGroup> _groups = [];

    // The group the form edits; 0 while it's a new one.
    private int _editingId;

    public GroupsViewModel(IComponentGroupRepository groups, ILogger logger)
        : base(logger)
    {
        _groupRepository = groups;

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(LoadAsync));
        NewCommand = ReactiveCommand.Create(() =>
        {
            ErrorMessage = null;
            SuccessMessage = null;
            SelectedGroup = null;
            ShowGroup(null);
        });
        SaveCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(SaveAsync));
        DeleteCommand = ReactiveCommand.CreateFromTask(
            () => SelectedGroup is { } group
                ? RunWithConfirmationAsync($"Delete the {group.Name} group? Packs already weighed into it keep its name.", () => DeleteAsync(group))
                : Task.CompletedTask,
            this.WhenAnyValue(vm => vm.SelectedGroup).Select(group => group is not null));

        // A refresh points the selection at the group's fresh copy without putting it back in the form over what's typed.
        this.WhenAnyValue(vm => vm.SelectedGroup).Skip(1).Where(_ => !IsBusyApplying).Subscribe(ShowGroup);
        ShowGroup(null);
    }

    public ObservableCollection<GroupRow> Groups { get; } = [];

    private GroupRow? _selectedGroup;
    public GroupRow? SelectedGroup
    {
        get => _selectedGroup;
        set => this.RaiseAndSetIfChanged(ref _selectedGroup, value);
    }

    private string _formTitle = "New Group";
    /// <summary>"New Group", or "Edit" and the name of the group the form holds.</summary>
    public string FormTitle
    {
        get => _formTitle;
        private set => this.RaiseAndSetIfChanged(ref _formTitle, value);
    }

    private string _editingName = string.Empty;
    public string EditingName
    {
        get => _editingName;
        set => this.RaiseAndSetIfChanged(ref _editingName, value);
    }

    private long _editingSortOrder;
    /// <summary>Where the group comes among the others: on a mix's packs, the worksheet and this list. A long, as the number box gives it.</summary>
    public long EditingSortOrder
    {
        get => _editingSortOrder;
        set => this.RaiseAndSetIfChanged(ref _editingSortOrder, value);
    }

    private long? _editingUseByHours;
    /// <summary>How long its packs keep once weighed, in hours; empty for packs that keep.</summary>
    public long? EditingUseByHours
    {
        get => _editingUseByHours;
        set => this.RaiseAndSetIfChanged(ref _editingUseByHours, value);
    }

    /// <summary>Reads the groups.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Empties the form for a new group.</summary>
    public ReactiveCommand<RxVoid, RxVoid> NewCommand { get; }

    /// <summary>Adds the form's group, or saves the changes to the one it holds.</summary>
    public ReactiveCommand<RxVoid, RxVoid> SaveCommand { get; }

    /// <summary>Deletes the selected group, once confirmed. Refused while any mix weighs part of a batch into it.</summary>
    public ReactiveCommand<RxVoid, RxVoid> DeleteCommand { get; }

    /// <summary>The Vim command line's <c>:e name</c>: picks the group the name means best, putting it in the form as a click does.</summary>
    public bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(Groups, group => group.Name, text) is not { } group)
        {
            return false;
        }

        SelectedGroup = group;
        return true;
    }

    private async Task LoadAsync()
    {
        await ReadGroupsAsync();
        ShowGroups(SelectedGroup?.Id);
    }

    private async Task ReadGroupsAsync() => _groups = await _groupRepository.GetAllAsync(CancellationToken.None);

    /// <summary>Lists the groups, selecting <paramref name="selectId"/>'s; a form whose group has gone empties for a new one.</summary>
    private void ShowGroups(int? selectId)
    {
        ApplyRefresh(() =>
        {
            Groups.Clear();
            foreach (var group in _groups)
            {
                Groups.Add(GroupRow.Of(group));
            }

            SelectedGroup = Groups.FirstOrDefault(g => g.Id == selectId);
        });

        // An empty new-group form takes the next order of the groups as they are now; one being typed into is left alone.
        if ((_editingId != 0 && SelectedGroup is null) || (_editingId == 0 && EditingName.Length == 0))
        {
            ShowGroup(null);
        }
    }

    /// <summary>Puts a group in the form, or an empty one, next in order, for a new group.</summary>
    private void ShowGroup(GroupRow? group)
    {
        _editingId = group?.Id ?? 0;
        FormTitle = group is null ? "New Group" : $"Edit {group.Name}";
        EditingName = group?.Name ?? string.Empty;
        EditingSortOrder = group?.SortOrder ?? (Groups.Count == 0 ? 0 : Groups.Max(g => g.SortOrder) + 1);
        EditingUseByHours = group?.UseByHours;
    }

    private async Task SaveAsync()
    {
        var group = new ComponentGroup
        {
            Id = _editingId,
            Name = EditingName,
            SortOrder = (int)Math.Clamp(EditingSortOrder, int.MinValue, int.MaxValue),
            UseByHours = EditingUseByHours is { } hours ? (int)Math.Clamp(hours, int.MinValue, int.MaxValue) : null,
        };
        var id = await _groupRepository.SaveAsync(group, CancellationToken.None);

        await ReadGroupsAsync();
        ShowGroups(id);
        ShowGroup(SelectedGroup);
        SuccessMessage = $"{group.Name} was saved.";
    }

    private async Task DeleteAsync(GroupRow group)
    {
        await _groupRepository.DeleteAsync(group.Id, CancellationToken.None);
        await ReadGroupsAsync();
        ShowGroups(null);
        SuccessMessage = $"{group.Name} was deleted.";
    }
}
