using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Linq;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The Mixes screen: TinapayanRMS's mixes by role, and the picked mix's batch divided into the component groups it's
/// weighed into, a pack each. Every line starts in the first group; a row's group picker moves that part of the line to
/// another group, and Move moves some grams of it, so one ingredient can be split between groups (sugar's 1,200 g as 900 g
/// in Main and 300 g in Wet). A split line's grams in the groups it was moved to stay as typed, and the group holding the
/// rest takes whatever RMS's recipe changes. Recipes are only read, from the copy the last sync made: they're changed in RMS.
/// </summary>
public sealed class MixesViewModel : ViewModelBase, IOpenByName
{
    private readonly IRecipeCopyRepository _recipes;
    private readonly IComponentGroupRepository _groupRepository;
    private readonly IMixLinePartRepository _parts;

    private MixDivider _divider = new([]);

    // Each RMS ingredient, for its category's name.
    private Dictionary<int, RmsIngredient> _ingredients = [];

    // Every mix's row, of which Mixes shows those the search lets through.
    private List<MixRow> _mixRows = [];

    // The picked mix as the copy from RMS has it.
    private RmsMixDetail? _mix;

    public MixesViewModel(IRecipeCopyRepository recipes, IComponentGroupRepository groups, IMixLinePartRepository parts, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _groupRepository = groups;
        _parts = parts;

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(() => LoadAsync(CancellationToken.None)));
        PickGroupCommand = ReactiveCommand.CreateFromTask<MixLineRow>(line => RunSafelyAsync(() => PickGroupAsync(line)));
        MoveCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(MoveAsync),
            this.WhenAnyValue(vm => vm.SelectedLine, vm => vm.MoveToGroupId, (line, to) => line is not null && to is not null && to != line.SavedGroupId));
        PutBackTogetherCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(PutBackTogetherAsync),
            this.WhenAnyValue(vm => vm.SelectedLine).Select(line => line is not null && IsDivided(line.IngredientId)));

        // A refresh points the selection at the mix's fresh copy, and LoadAsync reads its lines itself.
        LoadLatest(this.WhenAnyValue(vm => vm.SelectedMix).Where(_ => !IsBusyApplying), LoadMixAsync);
        this.WhenAnyValue(vm => vm.MixSearch).Skip(1).Subscribe(_ => ShowMixes());
        this.WhenAnyValue(vm => vm.SelectedLine).Subscribe(ShowMove);
    }

    /// <summary>The mixes the search lets through, under their roles.</summary>
    public ObservableCollection<MixRow> Mixes { get; } = [];

    private MixRow? _selectedMix;
    public MixRow? SelectedMix
    {
        get => _selectedMix;
        set => this.RaiseAndSetIfChanged(ref _selectedMix, value);
    }

    private string _mixSearch = string.Empty;
    /// <summary>Shows only the mixes whose name or role contains it.</summary>
    public string MixSearch
    {
        get => _mixSearch;
        set => this.RaiseAndSetIfChanged(ref _mixSearch, value);
    }

    /// <summary>The groups a part can be put in, in their order: the pickers' list.</summary>
    private IReadOnlyList<ComponentGroup> _groups = [];
    public IReadOnlyList<ComponentGroup> Groups
    {
        get => _groups;
        private set => this.RaiseAndSetIfChanged(ref _groups, value);
    }

    /// <summary>The picked mix's lines, a row for each group's part of each, in the mix's order within each group, the groups in theirs.</summary>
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

    private string _caption = "Pick a mix to see how its batch is divided.";
    /// <summary>The picked mix's role, batch weight and owner product.</summary>
    public string Caption
    {
        get => _caption;
        private set => this.RaiseAndSetIfChanged(ref _caption, value);
    }

    private string? _overSplitNote;
    /// <summary>The picked mix's lines split into more grams than RMS's recipe now has, which keeps it from being weighed; null when none.</summary>
    public string? OverSplitNote
    {
        get => _overSplitNote;
        private set => this.RaiseAndSetIfChanged(ref _overSplitNote, value);
    }

    private string _moveCaption = "Pick a line to move some of it to another group.";
    /// <summary>"Sugar: 900 g a batch in Main", what Move moves from.</summary>
    public string MoveCaption
    {
        get => _moveCaption;
        private set => this.RaiseAndSetIfChanged(ref _moveCaption, value);
    }

    private decimal? _moveGrams;
    /// <summary>How many grams a batch of the selected part to move; empty to move it all.</summary>
    public decimal? MoveGrams
    {
        get => _moveGrams;
        set => this.RaiseAndSetIfChanged(ref _moveGrams, value);
    }

    private int? _moveToGroupId;
    /// <summary>The group Move moves the grams to.</summary>
    public int? MoveToGroupId
    {
        get => _moveToGroupId;
        set => this.RaiseAndSetIfChanged(ref _moveToGroupId, value);
    }

    /// <summary>Reads the mixes from the copy of RMS, and the groups and the mixes' division, keeping the mix picked.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Moves a part, all of it, to the group its picker was set to (its GroupId).</summary>
    public ReactiveCommand<MixLineRow, RxVoid> PickGroupCommand { get; }

    /// <summary>Moves <see cref="MoveGrams"/> of the selected part, or all of it, to <see cref="MoveToGroupId"/>.</summary>
    public ReactiveCommand<RxVoid, RxVoid> MoveCommand { get; }

    /// <summary>Puts the selected line back whole in the first group.</summary>
    public ReactiveCommand<RxVoid, RxVoid> PutBackTogetherCommand { get; }

    /// <summary>The Vim command line's <c>:e name</c>: picks the mix the name means best, showing its lines as a click does.</summary>
    public bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(_mixRows, mix => mix.Name, text) is not { } mix)
        {
            return false;
        }

        if (!Mixes.Contains(mix))
        {
            MixSearch = string.Empty;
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
        _mixRows = [.. mixes.Select(MixRow.Of)];
        ShowMixes();

        await LoadMixAsync(SelectedMix, cancellationToken);
    }

    /// <summary>Lists the mixes the search lets through, keeping the one picked if it's among them.</summary>
    private void ShowMixes()
    {
        var search = MixSearch.Trim();
        ApplyRefresh(() =>
        {
            var picked = SelectedMix?.Id ?? _mix?.Mix.Id;
            Mixes.Clear();
            foreach (var mix in _mixRows.Where(m => search.Length == 0
                || m.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || m.Role.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)))
            {
                Mixes.Add(mix);
            }

            SelectedMix = Mixes.FirstOrDefault(m => m.Id == picked);
        });
    }

    /// <summary>The groups and how the mixes are divided into them.</summary>
    private async Task ReadGroupsAsync(CancellationToken cancellationToken)
    {
        Groups = await _groupRepository.GetAllAsync(cancellationToken);
        _divider = new MixDivider(await _parts.GetAllAsync(cancellationToken));
    }

    private async Task LoadMixAsync(MixRow? mix, CancellationToken cancellationToken)
    {
        _mix = mix is null ? null : await _recipes.GetMixAsync(mix.Id, cancellationToken);
        ShowMix();
    }

    /// <summary>Puts the picked mix's lines in their groups, keeping the selected part selected, or else <paramref name="select"/>.</summary>
    private void ShowMix((int IngredientId, int GroupId)? select = null)
    {
        var selected = SelectedLine is { } line ? (line.IngredientId, line.SavedGroupId) : select;
        Lines.Clear();
        if (_mix is not { Mix: var mix } detail)
        {
            Title = "Mixes";
            Caption = "Pick a mix to see how its batch is divided.";
            OverSplitNote = null;
            return;
        }

        Title = mix.Name;
        Caption = string.Create(CultureInfo.CurrentCulture, $"{mix.Role} · {mix.BatchWeight:#,0.#} g a batch")
            + (mix.OwnerProduct is { } owner ? $" · {owner}'s own" : string.Empty);

        var lines = detail.Lines.Select(l => new WeighLine(l.IngredientId, l.Ingredient, l.Grams)).ToList();
        var lineGrams = lines.GroupBy(l => l.IngredientId).ToDictionary(g => g.Key, g => g.First().Grams);
        var division = _divider.Divide(mix.Id, lines, 1m, Groups);
        var groupsOf = division.Groups.SelectMany(g => g.Lines.Select(l => l.IngredientId)).GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        for (var i = 0; i < division.Groups.Count; i++)
        {
            var (group, groupLines) = (division.Groups[i].Group, division.Groups[i].Lines);
            var section = new ListSection(i, string.Create(CultureInfo.CurrentCulture, $"{group.Name} · {groupLines.Sum(l => l.Grams):#,0.#} g"));
            foreach (var part in groupLines)
            {
                Lines.Add(new MixLineRow(
                    part.IngredientId,
                    part.Ingredient,
                    _ingredients.GetValueOrDefault(part.IngredientId)?.Category ?? string.Empty,
                    part.Grams,
                    lineGrams[part.IngredientId],
                    groupsOf[part.IngredientId] > 1 || part.Grams != lineGrams[part.IngredientId],
                    section,
                    group.Id));
            }
        }

        OverSplitNote = WorksheetRules.OverSplitNote([(mix.Name, division)]);
        SelectedLine = Lines.FirstOrDefault(l => (l.IngredientId, l.SavedGroupId) == selected)
            ?? Lines.FirstOrDefault(l => l.IngredientId == selected?.IngredientId);
    }

    /// <summary>What Move moves from: the selected part, and a group to move it to other than its own.</summary>
    private void ShowMove(MixLineRow? line)
    {
        MoveGrams = null;
        if (line is null)
        {
            MoveCaption = "Pick a line to move some of it to another group.";
            return;
        }

        var group = Groups.FirstOrDefault(g => g.Id == line.SavedGroupId)?.Name ?? "its group";
        MoveCaption = string.Create(CultureInfo.CurrentCulture, $"{line.Ingredient}: {line.Grams:#,0.####} g a batch in {group}");
        if (MoveToGroupId is null || MoveToGroupId == line.SavedGroupId)
        {
            MoveToGroupId = Groups.FirstOrDefault(g => g.Id != line.SavedGroupId)?.Id;
        }
    }

    private bool IsDivided(int ingredientId) => _mix is { Mix: var mix } && _divider.PartsOf(mix.Id, ingredientId).Count > 0;

    private Task PickGroupAsync(MixLineRow line)
    {
        if (line.GroupId == line.SavedGroupId)
        {
            return Task.CompletedTask;
        }

        var to = line.GroupId;
        line.GroupId = line.SavedGroupId;
        return MovePartAsync(line, to, null);
    }

    private Task MoveAsync() =>
        SelectedLine is { } line && MoveToGroupId is { } to ? MovePartAsync(line, to, MoveGrams) : Task.CompletedTask;

    /// <summary>Moves <paramref name="grams"/> of <paramref name="line"/>'s part, or all of it, to <paramref name="toGroupId"/>, and saves the line's new parts.</summary>
    private async Task MovePartAsync(MixLineRow line, int toGroupId, decimal? grams)
    {
        if (_mix is not { Mix: var mix })
        {
            return;
        }

        var to = Groups.FirstOrDefault(g => g.Id == toGroupId) ?? throw new BusinessRuleException("Pick one of the groups in the list.");
        var parts = MixLinePartRules.Move(
            _divider.PartsOf(mix.Id, line.IngredientId), line.Ingredient, line.LineGrams, Groups[0].Id, line.SavedGroupId, to.Id, grams);
        await _parts.SetAsync(mix.Id, line.IngredientId, parts, $"{mix.Name}: {line.Ingredient}", CancellationToken.None);

        var moved = grams ?? line.Grams;
        await RereadAsync(moved == line.Grams ? (line.IngredientId, to.Id) : null);
        SuccessMessage = string.Create(
            CultureInfo.CurrentCulture,
            $"{moved:#,0.####} g of {line.Ingredient} a batch goes in {to.Name} in {mix.Name} now.");
    }

    private async Task PutBackTogetherAsync()
    {
        if (_mix is not { Mix: var mix } || SelectedLine is not { } line)
        {
            return;
        }

        await _parts.SetAsync(mix.Id, line.IngredientId, [], $"{mix.Name}: {line.Ingredient}", CancellationToken.None);
        SelectedLine = null;
        await RereadAsync((line.IngredientId, Groups[0].Id));
        SuccessMessage = $"All of {line.Ingredient} goes in {Groups[0].Name} in {mix.Name} again.";
    }

    /// <summary>
    /// After a change to a line's parts: the groups and parts read again (another PC may have changed them too), and the
    /// lines put in them. A part moved whole is selected where it went (<paramref name="select"/>); otherwise the one it came from stays selected.
    /// </summary>
    private async Task RereadAsync((int IngredientId, int GroupId)? select)
    {
        await ReadGroupsAsync(CancellationToken.None);
        if (select is not null)
        {
            SelectedLine = null;
        }

        ShowMix(select);
    }
}
