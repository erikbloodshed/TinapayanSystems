using System.Collections.Immutable;
using System.Globalization;
using System.Reactive.Subjects;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Mixes;

/// <summary>
/// A mix's form as it stands: the mix, and its division, each part as (ingredient, group, grams or null for the rest), in
/// one order whatever order they were made in, so a division moved and moved back compares as unchanged.
/// </summary>
public sealed record MixFormSnapshot(int MixId, ImmutableArray<(int IngredientId, int GroupId, decimal? Grams)> Parts)
    : IFormSnapshot<MixFormSnapshot>
{
    public bool ShowsSameAs(MixFormSnapshot other) => MixId == other.MixId && Parts.SequenceEqual(other.Parts);
}

/// <summary>
/// One tab of the Mixes view: a mix's batch divided into the component groups it's weighed into, a pack each, as the WPF
/// app's Mixes screen showed it. Every line starts in the first group; a row's Group picker moves that part of the line to
/// another group, and Move moves some grams of it, so one ingredient can be split between groups (sugar's 1,200 g as 900 g
/// in Main and 300 g in Wet). A split line's grams in the groups it was moved to stay as typed, and the group holding the
/// rest takes whatever RMS's recipe changes. Unlike the WPF screen, a move is an edit, with its undo, and Save writes the
/// whole division at once, refused over a Save of the mix made since the form opened it (its DividedMix's xmin). The
/// recipe itself is only read, from the copy the last sync made: it's changed in RMS.
/// </summary>
public sealed class MixForm : RecordScreenState<MixFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    private const string PickText = "Pick a line to move some of it to another group.";
    private readonly MixesState _view;
    private readonly IRecipeCopyRepository _recipes;
    private readonly IMixLinePartRepository _parts;
    private readonly Subject<RmsMix?> _picks = new();

    /// <summary>The picked mix as the copy of RMS has it: its lines.</summary>
    private RmsMixDetail? _detail;

    /// <summary>What the products and made ingredients put on top of the picked mix, read with its lines.</summary>
    private IReadOnlyList<MixAddIn> _addIns = [];

    /// <summary>The division as the form holds it, saved or not: each divided ingredient's parts, none for one whole in the first group.</summary>
    private ImmutableDictionary<int, IReadOnlyList<LinePart>> _division = ImmutableDictionary<int, IReadOnlyList<LinePart>>.Empty;

    /// <summary>Counts the mixes read into the form, so one overtaken by a newer one is dropped.</summary>
    private int _formLoadVersion;

    internal MixForm(MixesState view, IRecipeCopyRepository recipes, IMixLinePartRepository parts, ILogger logger)
        : base(logger)
    {
        _view = view;
        _recipes = recipes;
        _parts = parts;
        // Save offers itself only when the division differs from what's saved, re-read on every change.
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle) or nameof(RecordId)))
            {
                History.RefreshDirty();
            }
        };
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        // Picking a mix reads it into the form; only a pick does, so a load leaves what's typed alone.
        LoadLatest(_picks, (mix, _) => LoadIntoFormAsync(mix));
        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty && _detail is not null);
        MoveCommand = new ScreenCommand(
            () => RunSafelyAsync(() => MovePart(SelectedLine!, MoveToGroupId!.Value, MoveGrams)),
            () => SelectedLine is { } line && MoveToGroupId is { } to && to != line.GroupId);
        PutBackTogetherCommand = new ScreenCommand(
            () => RunSafelyAsync(PutBackTogether),
            () => SelectedLine is { } line && PartsOf(line.IngredientId).Count > 0);
    }

    /// <summary>The view this form is a tab of: its list, its groups, and the load.</summary>
    public MixesState View => _view;

    private int _editingId;

    /// <summary>The mix the form holds, by RMS's id: 0 until one is read in.</summary>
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

    /// <summary>ITabForm: the mix the tab is for, as its tab and its address know it.</summary>
    public int RecordId => SelectedRow?.Id ?? EditingId;

    /// <summary>ITabForm: the name on the tab, the header's.</summary>
    public string TabTitle => HeaderTitle;

    private RmsMix? _selectedRow;

    /// <summary>The mix the form is for, as the list has it: <see cref="Pick"/> reads it in, a load points it at its fresh copy.</summary>
    public RmsMix? SelectedRow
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

    private string _headerTitle = "Mixes";

    /// <summary>The mix's name, or "Mixes" before one is read in.</summary>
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

    private string _caption = string.Empty;

    /// <summary>"Dough · 1,740 g a batch", and the product whose own mix it is.</summary>
    public string Caption
    {
        get => _caption;
        private set => RaiseAndSetIfChanged(ref _caption, value);
    }

    private IReadOnlyList<MixGroupSection> _sections = [];

    /// <summary>The groups the mix weighs into, in their order, each with its parts of the lines.</summary>
    public IReadOnlyList<MixGroupSection> Sections
    {
        get => _sections;
        private set => RaiseAndSetIfChanged(ref _sections, value);
    }

    /// <summary>Every group's parts, one after another, as <see cref="Sections"/> lists them.</summary>
    public IReadOnlyList<MixLineRow> Lines => [.. Sections.SelectMany(s => s.Lines)];

    private IReadOnlyList<MixAddInRow> _addInRows = [];

    /// <summary>What the products and made ingredients put on top of the mix, each in its group, whole.</summary>
    public IReadOnlyList<MixAddInRow> AddIns
    {
        get => _addInRows;
        private set => RaiseAndSetIfChanged(ref _addInRows, value);
    }

    private string? _overSplitNote;

    /// <summary>The lines split into more grams than RMS's recipe now has, which keeps the mix from being weighed; null when none.</summary>
    public string? OverSplitNote
    {
        get => _overSplitNote;
        private set => RaiseAndSetIfChanged(ref _overSplitNote, value);
    }

    private MixLineRow? _selectedLine;

    /// <summary>The part picked in the lines: what Move and Put Back Together act on.</summary>
    public MixLineRow? SelectedLine
    {
        get => _selectedLine;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedLine, value))
            {
                ShowMove(value);
            }
        }
    }

    private string _moveCaption = PickText;

    /// <summary>"Sugar: 900 g a batch in Main", what Move moves from.</summary>
    public string MoveCaption
    {
        get => _moveCaption;
        private set => RaiseAndSetIfChanged(ref _moveCaption, value);
    }

    private decimal? _moveGrams;

    /// <summary>How many grams a batch of the picked part to move; empty to move it all.</summary>
    public decimal? MoveGrams
    {
        get => _moveGrams;
        set => RaiseAndSetIfChanged(ref _moveGrams, value);
    }

    private int? _moveToGroupId;

    /// <summary>The group Move moves the grams to.</summary>
    public int? MoveToGroupId
    {
        get => _moveToGroupId;
        set => RaiseAndSetIfChanged(ref _moveToGroupId, value);
    }

    /// <summary>The groups a part can be put in, in their order: the pickers' list.</summary>
    public IReadOnlyList<ComponentGroup> Groups => _view.Groups;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    /// <summary>Never enabled: a mix is deleted in RMS.</summary>
    public ScreenCommand DeleteCommand { get; } = new(() => Task.CompletedTask, () => false);

    /// <summary>Saves the mix's division, all of it at once.</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Moves <see cref="MoveGrams"/> of the picked part, or all of it, to <see cref="MoveToGroupId"/>.</summary>
    public ScreenCommand MoveCommand { get; }

    /// <summary>Puts the picked line back whole in the first group.</summary>
    public ScreenCommand PutBackTogetherCommand { get; }

    /// <summary>The user picks <paramref name="mix"/> (a list's row, an address): it's read into the form, unless it's the one showing.</summary>
    public void Pick(RmsMix? mix)
    {
        if (mix?.Id != SelectedRow?.Id || mix is null)
        {
            SelectedRow = mix;
            _picks.OnNext(mix);
        }
    }

    /// <summary>A row's Group picker: all of the part moves to <paramref name="group"/>, one undo step.</summary>
    public Task PickGroupAsync(MixLineRow line, ComponentGroup? group) =>
        group is null || group.Id == line.GroupId ? Task.CompletedTask : RunSafelyAsync(() => MovePart(line, group.Id, null));

    /// <summary>
    /// An add-in's Group picker: all of it goes into <paramref name="group"/>, whatever grams a product puts in, one undo
    /// step. An add-in that goes with one of the mix's own lines moves with that line instead.
    /// </summary>
    public Task PickAddInGroupAsync(MixAddInRow addIn, ComponentGroup? group) =>
        group is null || group.Id == addIn.GroupId || addIn.WithLine ? Task.CompletedTask : RunSafelyAsync(() =>
        {
            var groups = _view.Groups;
            if (groups.All(g => g.Id != group.Id))
            {
                throw new BusinessRuleException("Pick one of the groups in the list.");
            }

            AsUndoStep(() => SetParts(addIn.IngredientId, group.Id == groups[0].Id ? [] : [new LinePart(group.Id, null)]));
            ShowMix();
        });

    /// <summary>What the form was showing as the view's load set out, and what the load found.</summary>
    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        /// <summary>The mix showing was saved since the form took it, with nothing typed: it's read into the form again.</summary>
        public bool SavedSince { get; set; }
    }

    /// <summary>The view's load sets out: what the form shows now, by id.</summary>
    internal Load BeginLoad() => new() { SelectedId = SelectedRow?.Id };

    /// <summary>
    /// The view's load, its list merged already: the form points at the mix's fresh copy, what's typed left as it is. Run
    /// within the form's own refresh, so nothing it writes is the user's.
    /// </summary>
    internal void TakeLoad(Load load, IReadOnlyDictionary<int, uint> versions)
    {
        SelectedRow = _view.List.Rows.FirstOrDefault(m => m.Id == load.SelectedId);
        if (EditingId != 0)
        {
            load.SavedSince = FollowSavedVersion(versions.TryGetValue(EditingId, out var version) ? version : null);
        }
    }

    /// <summary>
    /// The view's load is merged: a mix saved since, with nothing typed, is read into the form again; otherwise its lines are
    /// read again, as a sync may have changed the recipe, and the division as typed laid over them.
    /// </summary>
    internal async Task EndLoadAsync(Load load)
    {
        if (load.SavedSince && SelectedRow is { } savedAgain)
        {
            await LoadIntoFormAsync(savedAgain);
        }
        else if (SelectedRow is { } showing && showing.Id == EditingId)
        {
            _detail = await _recipes.GetMixAsync(showing.Id, CancellationToken.None);
            _addIns = await _recipes.GetMixAddInsAsync(showing.Id, CancellationToken.None);
            HeaderTitle = showing.Name;
            ShowMix();
        }

        OpenRecordAskedFor();
    }

    /// <summary>The parts <paramref name="ingredientId"/>'s line is divided into, as the form holds them; none when it's whole.</summary>
    private IReadOnlyList<LinePart> PartsOf(int ingredientId) => _division.GetValueOrDefault(ingredientId) ?? [];

    /// <summary>Moves <paramref name="grams"/> of <paramref name="line"/>'s part, or all of it, to <paramref name="toGroupId"/>: one undo step.</summary>
    private void MovePart(MixLineRow line, int toGroupId, decimal? grams)
    {
        var groups = _view.Groups;
        var to = groups.FirstOrDefault(g => g.Id == toGroupId) ?? throw new BusinessRuleException("Pick one of the groups in the list.");
        var parts = MixLinePartRules.Move(PartsOf(line.IngredientId), line.Ingredient, line.LineGrams, groups[0].Id, line.GroupId, to.Id, grams);
        var movedAll = (grams ?? line.Grams) == line.Grams;
        AsUndoStep(() => SetParts(line.IngredientId, parts));
        // A part moved whole is picked where it went; one split keeps the part it came from picked.
        ShowMix(movedAll ? (line.IngredientId, to.Id) : (line.IngredientId, line.GroupId));
    }

    /// <summary>Puts the picked line back whole in the first group: one undo step.</summary>
    private void PutBackTogether()
    {
        if (SelectedLine is not { } line || _view.Groups.Count == 0)
        {
            return;
        }

        AsUndoStep(() => SetParts(line.IngredientId, []));
        ShowMix((line.IngredientId, _view.Groups[0].Id));
    }

    private void SetParts(int ingredientId, IReadOnlyList<LinePart> parts) =>
        _division = parts.Count == 0 ? _division.Remove(ingredientId) : _division.SetItem(ingredientId, parts);

    /// <summary>
    /// Save: the division of every line in the recipe, and the group of every add-in, as the form holds them, refused over a
    /// Save since the form opened it.
    /// </summary>
    private async Task SaveAsync()
    {
        var mix = _detail!.Mix;
        var lines = _detail.Lines.Select(l => (l.IngredientId, l.Ingredient))
            .Concat(_addIns.Select(a => (a.IngredientId, a.Ingredient)))
            .DistinctBy(l => l.IngredientId)
            .Select(l => new LineDivision(l.IngredientId, l.Ingredient, PartsOf(l.IngredientId)))
            .ToList();
        await _parts.SaveMixAsync(mix.Id, mix.Name, lines, SavedVersionToSend, CancellationToken.None);
        var saved = await _parts.GetMixAsync(mix.Id, CancellationToken.None);
        History.Clear();
        SavedVersion = saved.Version;
        _division = DivisionOf(saved.Parts);
        ShowMix();
        History.MarkClean();
        SuccessMessage = $"{mix.Name} was saved.";
    }

    /// <summary>
    /// The picked mix's lines and its division as saved, read again so they're what's saved. A read overtaken by a newer one
    /// (another pick) is dropped. Nothing picked empties the form.
    /// </summary>
    private async Task LoadIntoFormAsync(RmsMix? mix)
    {
        if (mix is null)
        {
            ClearForm();
            return;
        }

        var version = ++_formLoadVersion;
        RmsMixDetail detail;
        IReadOnlyList<MixAddIn> addIns;
        SavedMixDivision saved;
        try
        {
            detail = await _recipes.GetMixAsync(mix.Id, CancellationToken.None);
            addIns = await _recipes.GetMixAddInsAsync(mix.Id, CancellationToken.None);
            saved = await _parts.GetMixAsync(mix.Id, CancellationToken.None);
        }
        catch (Exception) when (version == _formLoadVersion)
        {
            // Nothing of the picked one's came: the form mustn't go on showing another mix under its row.
            ClearForm();
            throw;
        }

        if (version != _formLoadVersion)
        {
            return;
        }

        History.Clear();
        if (mix.Id != EditingId)
        {
            FormVersion++;
            SelectedLine = null;
        }

        EditingId = mix.Id;
        SavedVersion = saved.Version;
        HeaderTitle = mix.Name;
        _detail = detail;
        _addIns = addIns;
        _division = DivisionOf(saved.Parts);
        ShowMix();
        History.MarkClean();
    }

    private void ClearForm()
    {
        History.Clear();
        SelectedRow = null;
        FormVersion++;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = "Mixes";
        _detail = null;
        _addIns = [];
        _division = ImmutableDictionary<int, IReadOnlyList<LinePart>>.Empty;
        ShowMix();
        History.MarkClean();
    }

    private static ImmutableDictionary<int, IReadOnlyList<LinePart>> DivisionOf(IEnumerable<MixLinePart> parts) =>
        parts.GroupBy(p => p.RmsIngredientId)
            .ToImmutableDictionary(g => g.Key, g => (IReadOnlyList<LinePart>)[.. g.Select(p => new LinePart(p.GroupId, p.Grams))]);

    /// <summary>
    /// Lays the mix's lines out in their groups as the form's division has them, keeping the picked part picked, or else
    /// <paramref name="select"/>, or else the same ingredient's part in another group.
    /// </summary>
    private void ShowMix((int IngredientId, int GroupId)? select = null)
    {
        var selected = select ?? (SelectedLine is { } line ? (line.IngredientId, line.GroupId) : null);
        if (_detail is not { Mix: var mix } detail)
        {
            Caption = string.Empty;
            Sections = [];
            AddIns = [];
            OverSplitNote = null;
            SelectedLine = null;
            return;
        }

        Caption = string.Create(CultureInfo.CurrentCulture, $"{mix.Role} · {mix.BatchWeight:#,0.#} g a batch")
            + (mix.OwnerProduct is { } owner ? $" · {owner}'s own" : string.Empty);
        var lines = detail.Lines.Select(l => new WeighLine(l.IngredientId, l.Ingredient, l.Grams)).ToList();
        var lineGrams = lines.GroupBy(l => l.IngredientId).ToDictionary(g => g.Key, g => g.First().Grams);
        var divider = new MixDivider(_division.SelectMany(d => d.Value.Select(p =>
            new MixLinePart { RmsSubAssemblyId = mix.Id, RmsIngredientId = d.Key, GroupId = p.GroupId, Grams = p.Grams })));
        var division = divider.Divide(mix.Id, lines, 1m, _view.Groups);
        var groupsOf = division.Groups.SelectMany(g => g.Lines.Select(l => l.IngredientId)).GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        Sections =
        [
            .. division.Groups.Select(g => new MixGroupSection(g.Group, g.Lines.Select(part => new MixLineRow(
                part.IngredientId,
                part.Ingredient,
                _view.CategoryOf(part.IngredientId),
                part.Grams,
                lineGrams[part.IngredientId],
                groupsOf[part.IngredientId] > 1 || part.Grams != lineGrams[part.IngredientId],
                g.Group)))),
        ];
        RaisePropertyChanged(nameof(Lines));
        AddIns = _view.Groups.Count == 0 ? [] : [.. _addIns.Select(a => AddInRow(a, divider, lineGrams.ContainsKey(a.IngredientId)))];
        OverSplitNote = WorksheetRules.OverSplitNote([(mix.Name, division)]);
        var rows = Lines;
        SelectedLine = rows.FirstOrDefault(l => (l.IngredientId, l.GroupId) == selected)
            ?? rows.FirstOrDefault(l => l.IngredientId == selected?.IngredientId);
    }

    /// <summary>
    /// An add-in as the form's division puts it: in the group holding its line's rest, as MixDivider weighs it, the first
    /// group when it has none.
    /// </summary>
    private MixAddInRow AddInRow(MixAddIn addIn, MixDivider divider, bool withLine)
    {
        var groups = _view.Groups;
        var group = divider.PartsOf(_detail!.Mix.Id, addIn.IngredientId)
            .Where(p => p.Grams is null)
            .Select(p => groups.FirstOrDefault(g => g.Id == p.GroupId))
            .FirstOrDefault(g => g is not null) ?? groups[0];
        var usedBy = string.Join(", ", addIn.Uses.Select(u => string.Create(CultureInfo.CurrentCulture, $"{u.By} {u.Grams:#,0.####} g")));
        return new MixAddInRow(addIn.IngredientId, addIn.Ingredient, _view.CategoryOf(addIn.IngredientId), usedBy, group, withLine);
    }

    /// <summary>What Move moves from: the picked part, and a group to move it to other than its own.</summary>
    private void ShowMove(MixLineRow? line)
    {
        MoveGrams = null;
        if (line is null)
        {
            MoveCaption = PickText;
            return;
        }

        MoveCaption = string.Create(CultureInfo.CurrentCulture, $"{line.Ingredient}: {line.Grams:#,0.####} g a batch in {line.Group.Name}");
        if (MoveToGroupId is null || MoveToGroupId == line.GroupId || _view.Groups.All(g => g.Id != MoveToGroupId))
        {
            MoveToGroupId = _view.Groups.FirstOrDefault(g => g.Id != line.GroupId)?.Id;
        }
    }

    protected override MixFormSnapshot CaptureSnapshot() => new(
        EditingId,
        [.. _division
            .SelectMany(d => d.Value.Select(p => (IngredientId: d.Key, p.GroupId, p.Grams)))
            .OrderBy(p => p.IngredientId)
            .ThenBy(p => p.GroupId)
            .ThenBy(p => p.Grams is null ? 0 : 1)]);

    protected override void RestoreSnapshot(MixFormSnapshot snapshot, MixFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        _division = snapshot.Parts
            .GroupBy(p => p.IngredientId)
            .ToImmutableDictionary(g => g.Key, g => (IReadOnlyList<LinePart>)[.. g.Select(p => new LinePart(p.GroupId, p.Grams))]);
        ShowMix();
    }

    protected override string UnsavedChangesName => HeaderTitle;

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync() => LoadIntoFormAsync(SelectedRow);

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, m => m.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedRow?.Id;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.FirstOrDefault(m => m.Id == id) is not { } mix)
        {
            return false;
        }

        Pick(mix);
        return true;
    }

    /// <summary>IRecordScreen, for the Vim command line's <c>:e name</c>: the view opens it, in its tab or the preview tab.</summary>
    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
