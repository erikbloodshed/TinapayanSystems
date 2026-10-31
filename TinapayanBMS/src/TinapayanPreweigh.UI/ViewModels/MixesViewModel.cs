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
/// The Mixes screen: TinapayanRMS's mixes by role, and the picked mix's lines split into the component groups they're
/// weighed into. A line's group picker puts that ingredient in a group for this mix only (a mix-line assignment); picking
/// the group its ingredient or category would give it anyway takes that assignment away again, so the line follows the
/// ingredient from then on. Recipes are only read, from the copy the last sync made: they're changed in RMS.
/// </summary>
public sealed class MixesViewModel : ViewModelBase, IOpenByName
{
    private readonly IRecipeCopyRepository _recipes;
    private readonly IComponentGroupRepository _groupRepository;
    private readonly IGroupAssignmentRepository _assignments;

    private GroupResolver _resolver = new([]);

    // Each RMS ingredient's category, for the lines' groups that come from it.
    private Dictionary<int, RmsIngredient> _ingredients = [];

    // The picked mix as the copy from RMS has it.
    private RmsMixDetail? _mix;

    public MixesViewModel(IRecipeCopyRepository recipes, IComponentGroupRepository groups, IGroupAssignmentRepository assignments, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _groupRepository = groups;
        _assignments = assignments;

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(() => LoadAsync(CancellationToken.None)));
        PickGroupCommand = ReactiveCommand.CreateFromTask<MixLineRow>(line => RunSafelyAsync(() => PickGroupAsync(line)));
        UseIngredientGroupCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(UseIngredientGroupAsync),
            this.WhenAnyValue(vm => vm.SelectedLine).Select(line => line?.From == AssignmentScope.MixLine));

        // A refresh points the selection at the mix's fresh copy, and LoadAsync reads its lines itself.
        LoadLatest(this.WhenAnyValue(vm => vm.SelectedMix).Where(_ => !IsBusyApplying), LoadMixAsync);
    }

    public ObservableCollection<MixRow> Mixes { get; } = [];

    private MixRow? _selectedMix;
    public MixRow? SelectedMix
    {
        get => _selectedMix;
        set => this.RaiseAndSetIfChanged(ref _selectedMix, value);
    }

    /// <summary>The groups a line can be put in, in their order: the line picker's list.</summary>
    private IReadOnlyList<ComponentGroup> _groups = [];
    public IReadOnlyList<ComponentGroup> Groups
    {
        get => _groups;
        private set => this.RaiseAndSetIfChanged(ref _groups, value);
    }

    /// <summary>The picked mix's lines, in its order within each group, the groups in theirs and Unassigned last.</summary>
    public ObservableCollection<MixLineRow> Lines { get; } = [];

    private MixLineRow? _selectedLine;
    public MixLineRow? SelectedLine
    {
        get => _selectedLine;
        set => this.RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private string _title = "Mixes";
    /// <summary>The picked mix's name, or "Mixes" with none picked.</summary>
    public string Title
    {
        get => _title;
        private set => this.RaiseAndSetIfChanged(ref _title, value);
    }

    private string _caption = "Pick a mix to see its ingredients by group.";
    /// <summary>The picked mix's role, batch weight and owner product.</summary>
    public string Caption
    {
        get => _caption;
        private set => this.RaiseAndSetIfChanged(ref _caption, value);
    }

    private string? _unassignedNote;
    /// <summary>Which of the picked mix's ingredients are in no group, which keeps it from being weighed; null when none.</summary>
    public string? UnassignedNote
    {
        get => _unassignedNote;
        private set => this.RaiseAndSetIfChanged(ref _unassignedNote, value);
    }

    /// <summary>Reads the mixes from the copy of RMS, and the groups and assignments, keeping the mix picked.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Saves the group a line's picker was set to (its GroupId), for this mix only.</summary>
    public ReactiveCommand<MixLineRow, RxVoid> PickGroupCommand { get; }

    /// <summary>Takes the selected line's own assignment away, so it goes where its ingredient or category puts it.</summary>
    public ReactiveCommand<RxVoid, RxVoid> UseIngredientGroupCommand { get; }

    /// <summary>The Vim command line's <c>:e name</c>: picks the mix the name means best, showing its lines as a click does.</summary>
    public bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(Mixes, mix => mix.Name, text) is not { } mix)
        {
            return false;
        }

        SelectedMix = mix;
        return true;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var mixes = await _recipes.GetMixesAsync(cancellationToken);
        var ingredients = await _recipes.GetIngredientsAsync(cancellationToken);
        await ReadGroupsAsync(cancellationToken);
        _ingredients = ingredients.ToDictionary(i => i.Id);

        ApplyRefresh(() =>
        {
            var picked = SelectedMix?.Id;
            Mixes.Clear();
            foreach (var mix in mixes)
            {
                Mixes.Add(MixRow.Of(mix));
            }

            SelectedMix = Mixes.FirstOrDefault(m => m.Id == picked);
        });

        await LoadMixAsync(SelectedMix, cancellationToken);
    }

    /// <summary>The groups and the assignments, which a line's group is worked out from with its ingredient's category.</summary>
    private async Task ReadGroupsAsync(CancellationToken cancellationToken)
    {
        Groups = await _groupRepository.GetAllAsync(cancellationToken);
        _resolver = new GroupResolver(await _assignments.GetAllAsync(cancellationToken));
    }

    private async Task LoadMixAsync(MixRow? mix, CancellationToken cancellationToken)
    {
        _mix = mix is null ? null : await _recipes.GetMixAsync(mix.Id, cancellationToken);
        ShowMix();
    }

    /// <summary>Puts the picked mix's lines in their groups, keeping the selected line selected.</summary>
    private void ShowMix()
    {
        var selected = SelectedLine?.IngredientId;
        Lines.Clear();
        if (_mix is not { Mix: var mix } detail)
        {
            Title = "Mixes";
            Caption = "Pick a mix to see its ingredients by group.";
            UnassignedNote = null;
            return;
        }

        Title = mix.Name;
        Caption = string.Create(CultureInfo.CurrentCulture, $"{mix.Role} · {mix.BatchWeight:#,0.#} g a batch")
            + (mix.OwnerProduct is { } owner ? $" · {owner}'s own" : string.Empty);

        var lines = detail.Lines
            .Select(l => new WeighLine(l.IngredientId, l.Ingredient, _ingredients.GetValueOrDefault(l.IngredientId)?.CategoryId, l.Grams))
            .ToList();
        var split = _resolver.Split(mix.Id, lines, Groups);
        for (var i = 0; i < split.Count; i++)
        {
            var (group, groupLines) = (split[i].Group, split[i].Lines);
            var section = new ListSection(
                i,
                group is null ? "Unassigned" : string.Create(CultureInfo.CurrentCulture, $"{group.Name} · {groupLines.Sum(l => l.Grams):#,0.#} g"));
            foreach (var line in groupLines)
            {
                var resolved = _resolver.Resolve(mix.Id, line.IngredientId, line.CategoryId);
                Lines.Add(new MixLineRow(
                    line.IngredientId,
                    line.Ingredient,
                    _ingredients.GetValueOrDefault(line.IngredientId)?.Category ?? string.Empty,
                    line.Grams,
                    section,
                    group?.Id,
                    group is null ? null : resolved.From));
            }
        }

        var unassigned = split.Where(s => s.Group is null).SelectMany(s => s.Lines).Select(l => l.Ingredient).ToList();
        UnassignedNote = unassigned.Count == 0 ? null
            : $"{(unassigned.Count == 1 ? "1 ingredient has" : $"{unassigned.Count} ingredients have")} no group: {string.Join(", ", unassigned)}. "
                + "Pick one for each before this mix is weighed.";
        SelectedLine = Lines.FirstOrDefault(l => l.IngredientId == selected);
    }

    private async Task PickGroupAsync(MixLineRow line)
    {
        if (_mix is not { Mix: var mix } || line.GroupId == line.SavedGroupId)
        {
            return;
        }

        var picked = Groups.FirstOrDefault(g => g.Id == line.GroupId);
        if (picked is null)
        {
            line.GroupId = line.SavedGroupId;
            throw new BusinessRuleException("Pick one of the groups in the list.");
        }

        // The group the line would have without an assignment of its own: picking it takes the line's own away.
        var category = _ingredients.GetValueOrDefault(line.IngredientId)?.CategoryId;
        var followsIngredient = _resolver.Resolve(null, line.IngredientId, category).GroupId == picked.Id;
        try
        {
            await _assignments.SetAsync(
                AssignmentKey.ForMixLine(mix.Id, line.IngredientId), followsIngredient ? null : picked.Id, $"{mix.Name}: {line.Ingredient}", CancellationToken.None);
        }
        catch
        {
            line.GroupId = line.SavedGroupId;
            throw;
        }

        await RereadAsync();
        SuccessMessage = followsIngredient
            ? $"{line.Ingredient} goes in {picked.Name} in {mix.Name}, as it does everywhere."
            : $"{line.Ingredient} goes in {picked.Name} in {mix.Name} only.";
    }

    private async Task UseIngredientGroupAsync()
    {
        if (_mix is not { Mix: var mix } || SelectedLine is not { From: AssignmentScope.MixLine } line)
        {
            return;
        }

        await _assignments.SetAsync(AssignmentKey.ForMixLine(mix.Id, line.IngredientId), null, line.Ingredient, CancellationToken.None);
        await RereadAsync();
        SuccessMessage = Lines.FirstOrDefault(l => l.IngredientId == line.IngredientId) is { SavedGroupId: { } groupId }
            ? $"{line.Ingredient} goes in {Groups.First(g => g.Id == groupId).Name} in {mix.Name}, as it does everywhere."
            : $"{line.Ingredient} has no group in {mix.Name} now. Pick one for it, or give the ingredient one.";
    }

    /// <summary>After a change of assignment: the groups and assignments read again (another PC may have changed them too), and the lines put in them.</summary>
    private async Task RereadAsync()
    {
        await ReadGroupsAsync(CancellationToken.None);
        ShowMix();
    }
}
