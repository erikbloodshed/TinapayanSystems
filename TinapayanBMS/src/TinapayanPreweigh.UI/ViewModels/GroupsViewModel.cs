using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Linq;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The Groups screen: the component groups themselves (name, order, how long their packs keep), each RMS ingredient
/// category's group, and each ingredient's group, its own or its category's. A mix can still pick a group of its own for an
/// ingredient, on the Mixes screen; the ingredient list counts the mixes that do.
/// </summary>
public sealed class GroupsViewModel : ViewModelBase, IRecordScreen, IOpenByName
{
    private readonly IRecipeCopyRepository _recipes;
    private readonly IComponentGroupRepository _groupRepository;
    private readonly IGroupAssignmentRepository _assignmentRepository;

    private IReadOnlyList<ComponentGroup> _groups = [];
    private IReadOnlyList<GroupAssignment> _assignments = [];
    private IReadOnlyList<RmsCategory> _categories = [];
    private IReadOnlyList<RmsIngredient> _ingredients = [];

    // Every ingredient's row, of which Ingredients shows those the search and the filter let through.
    private List<IngredientRow> _ingredientRows = [];

    // The group the form edits; 0 while it's a new one.
    private int _editingId;

    public GroupsViewModel(IRecipeCopyRepository recipes, IComponentGroupRepository groups, IGroupAssignmentRepository assignments, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _groupRepository = groups;
        _assignmentRepository = assignments;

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
        PickCategoryGroupCommand = ReactiveCommand.CreateFromTask<CategoryRow>(row => RunSafelyAsync(() => PickCategoryGroupAsync(row)));
        PickIngredientGroupCommand = ReactiveCommand.CreateFromTask<IngredientRow>(row => RunSafelyAsync(() => PickIngredientGroupAsync(row)));

        // A refresh points the selection at the group's fresh copy without putting it back in the form over what's typed.
        this.WhenAnyValue(vm => vm.SelectedGroup).Skip(1).Where(_ => !IsBusyApplying).Subscribe(ShowGroup);
        this.WhenAnyValue(vm => vm.IngredientSearch, vm => vm.ShowUnassignedOnly).Skip(1).Subscribe(_ => ShowIngredients());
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

    /// <summary>A category's picker: no group, or one of the groups.</summary>
    private IReadOnlyList<GroupOption> _categoryOptions = [];
    public IReadOnlyList<GroupOption> CategoryOptions
    {
        get => _categoryOptions;
        private set => this.RaiseAndSetIfChanged(ref _categoryOptions, value);
    }

    /// <summary>An ingredient's picker: its category's group, or one of the groups.</summary>
    private IReadOnlyList<GroupOption> _ingredientOptions = [];
    public IReadOnlyList<GroupOption> IngredientOptions
    {
        get => _ingredientOptions;
        private set => this.RaiseAndSetIfChanged(ref _ingredientOptions, value);
    }

    /// <summary>RMS's ingredient categories, by name.</summary>
    public ObservableCollection<CategoryRow> Categories { get; } = [];

    /// <summary>RMS's ingredients by name, those the search and the Unassigned filter let through.</summary>
    public ObservableCollection<IngredientRow> Ingredients { get; } = [];

    private string _ingredientSearch = string.Empty;
    /// <summary>Shows only the ingredients whose name or category contains it.</summary>
    public string IngredientSearch
    {
        get => _ingredientSearch;
        set => this.RaiseAndSetIfChanged(ref _ingredientSearch, value);
    }

    private bool _showUnassignedOnly;
    public bool ShowUnassignedOnly
    {
        get => _showUnassignedOnly;
        set => this.RaiseAndSetIfChanged(ref _showUnassignedOnly, value);
    }

    private string _ingredientCountText = string.Empty;
    /// <summary>"212 ingredients · 40 unassigned".</summary>
    public string IngredientCountText
    {
        get => _ingredientCountText;
        private set => this.RaiseAndSetIfChanged(ref _ingredientCountText, value);
    }

    /// <summary>Reads the groups and assignments, then the categories and ingredients from the copy of RMS.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Empties the form for a new group.</summary>
    public ReactiveCommand<RxVoid, RxVoid> NewCommand { get; }

    /// <summary>Adds the form's group, or saves the changes to the one it holds.</summary>
    public ReactiveCommand<RxVoid, RxVoid> SaveCommand { get; }

    /// <summary>Deletes the selected group, once confirmed. Refused while anything is assigned to it.</summary>
    public ReactiveCommand<RxVoid, RxVoid> DeleteCommand { get; }

    /// <summary>Saves the group a category's picker was set to (its GroupId).</summary>
    public ReactiveCommand<CategoryRow, RxVoid> PickCategoryGroupCommand { get; }

    /// <summary>Saves the group an ingredient's picker was set to (its OwnGroupId).</summary>
    public ReactiveCommand<IngredientRow, RxVoid> PickIngredientGroupCommand { get; }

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
        // The groups first, so they show even when the copy can't be read.
        await ReadGroupsAsync();
        ShowGroups(SelectedGroup?.Id);

        var categories = await _recipes.GetCategoriesAsync(CancellationToken.None);
        var ingredients = await _recipes.GetIngredientsAsync(CancellationToken.None);
        _categories = categories;
        _ingredients = ingredients;
        ShowAssignments();
    }

    private async Task ReadGroupsAsync()
    {
        _groups = await _groupRepository.GetAllAsync(CancellationToken.None);
        _assignments = await _assignmentRepository.GetAllAsync(CancellationToken.None);
        CategoryOptions = [new(GroupOption.NoneId, "No group"), .. _groups.Select(g => new GroupOption(g.Id, g.Name))];
        IngredientOptions = [new(GroupOption.NoneId, "Its category's"), .. _groups.Select(g => new GroupOption(g.Id, g.Name))];
    }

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

    /// <summary>Each category's group, and where each ingredient goes, from the assignments as last read.</summary>
    private void ShowAssignments()
    {
        var resolver = new GroupResolver(_assignments);
        var names = _groups.ToDictionary(g => g.Id, g => g.Name);
        var byCategory = _assignments.Where(a => a is { Scope: AssignmentScope.Category, RmsCategoryId: not null })
            .ToDictionary(a => a.RmsCategoryId!.Value, a => a.GroupId);
        var byIngredient = _assignments.Where(a => a is { Scope: AssignmentScope.Ingredient, RmsIngredientId: not null })
            .ToDictionary(a => a.RmsIngredientId!.Value, a => a.GroupId);
        var mixExceptions = _assignments.Where(a => a is { Scope: AssignmentScope.MixLine, RmsIngredientId: not null })
            .GroupBy(a => a.RmsIngredientId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        var counts = _ingredients.GroupBy(i => i.CategoryId).ToDictionary(g => g.Key, g => g.Count());

        Categories.Clear();
        foreach (var category in _categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Categories.Add(new CategoryRow(
                category.Id, category.Name, category.Type, counts.GetValueOrDefault(category.Id), byCategory.GetValueOrDefault(category.Id)));
        }

        _ingredientRows =
        [
            .. _ingredients.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Select(i =>
            {
                var resolved = resolver.Resolve(null, i.Id, i.CategoryId);
                var goesIn = resolved.GroupId is { } id && names.TryGetValue(id, out var name) ? name : null;
                return new IngredientRow(
                    i.Id,
                    i.Name,
                    i.CategoryId,
                    i.Category,
                    byIngredient.GetValueOrDefault(i.Id),
                    goesIn ?? "Unassigned",
                    goesIn is null ? null : resolved.From,
                    mixExceptions.GetValueOrDefault(i.Id));
            }),
        ];
        ShowIngredients();
    }

    private void ShowIngredients()
    {
        var search = IngredientSearch.Trim();
        Ingredients.Clear();
        foreach (var row in _ingredientRows.Where(r =>
            (!ShowUnassignedOnly || r.IsUnassigned)
            && (search.Length == 0
                || r.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || r.Category.Contains(search, StringComparison.CurrentCultureIgnoreCase))))
        {
            Ingredients.Add(row);
        }

        var unassigned = _ingredientRows.Count(r => r.IsUnassigned);
        IngredientCountText = string.Create(
            CultureInfo.CurrentCulture, $"{_ingredientRows.Count:#,0} {(_ingredientRows.Count == 1 ? "ingredient" : "ingredients")} · {unassigned:#,0} unassigned");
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
        ShowAssignments();
        SuccessMessage = $"{group.Name} was saved.";
    }

    private async Task DeleteAsync(GroupRow group)
    {
        await _groupRepository.DeleteAsync(group.Id, CancellationToken.None);
        await ReadGroupsAsync();
        ShowGroups(null);
        ShowAssignments();
        SuccessMessage = $"{group.Name} was deleted.";
    }

    private async Task PickCategoryGroupAsync(CategoryRow row)
    {
        if (row.GroupId == row.SavedGroupId)
        {
            return;
        }

        var picked = await SaveAssignmentAsync(() => row.GroupId = row.SavedGroupId, AssignmentKey.ForCategory(row.Id), row.GroupId, row.Name);
        SuccessMessage = picked is null
            ? $"{row.Name} has no group now. Its ingredients go in one only if they have their own."
            : $"The ingredients in {row.Name} go in {picked.Name}, unless they have a group of their own.";
    }

    private async Task PickIngredientGroupAsync(IngredientRow row)
    {
        if (row.OwnGroupId == row.SavedOwnGroupId)
        {
            return;
        }

        var picked = await SaveAssignmentAsync(() => row.OwnGroupId = row.SavedOwnGroupId, AssignmentKey.ForIngredient(row.Id), row.OwnGroupId, row.Name);
        SuccessMessage = picked is not null
            ? $"{row.Name} goes in {picked.Name}, whatever its category."
            : _ingredientRows.FirstOrDefault(r => r.Id == row.Id) is { IsUnassigned: false } now
                ? $"{row.Name} goes where its category puts it: {now.GoesIn}."
                : $"{row.Name} goes where its category puts it, which is nowhere yet. Give {row.Category} a group, or {row.Name} one of its own.";
    }

    /// <summary>
    /// Saves an assignment to <paramref name="groupId"/>, or takes it away for <see cref="GroupOption.NoneId"/>, then shows
    /// everything it changed. A save that fails puts the picker back (<paramref name="revert"/>). Returns the group picked.
    /// </summary>
    private async Task<ComponentGroup?> SaveAssignmentAsync(Action revert, AssignmentKey key, int groupId, string name)
    {
        var picked = _groups.FirstOrDefault(g => g.Id == groupId);
        try
        {
            if (picked is null && groupId != GroupOption.NoneId)
            {
                throw new BusinessRuleException("Pick one of the groups in the list.");
            }

            await _assignmentRepository.SetAsync(key, picked?.Id, name, CancellationToken.None);
        }
        catch
        {
            revert();
            throw;
        }

        await ReadGroupsAsync();
        ShowGroups(SelectedGroup?.Id);
        ShowAssignments();
        return picked;
    }
}
