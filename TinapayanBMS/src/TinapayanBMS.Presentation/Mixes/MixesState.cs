using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Mixes;

/// <summary>
/// The Mixes view: TinapayanRMS's mixes in folders by role (<see cref="List"/>), beside a strip of tabs, each a mix's form
/// (<see cref="MixForm"/>), where its batch is divided into the component groups. A mix picked in the list opens in the
/// preview tab, which the next pick replaces while it holds nothing unsaved. As TinapayanRMS's record views, the port's
/// Phase 5. There's no New: the mixes are RMS's, read from the copy the last sync made.
/// </summary>
public sealed class MixesState : RecordViewState<MixForm>, IMixesListHost
{
    private readonly IRecipeCopyRepository _recipes;
    private readonly IComponentGroupRepository _groups;
    private readonly IMixLinePartRepository _parts;
    private readonly ILogger _logger;
    private Dictionary<int, string> _categories = [];

    public MixesState(
        IRecipeCopyRepository recipes, IComponentGroupRepository groups, IMixLinePartRepository parts, IViewStateStore viewStateStore, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _groups = groups;
        _parts = parts;
        _logger = logger;
        List = new MixesList(this, viewStateStore);
        // Runs each time the page opens (ScreenBase) and after a sync. It merges rather than replaces, so each form keeps
        // what's typed while picking up what changed elsewhere.
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => Task.CompletedTask, () => false);
    }

    /// <summary>The list: the mixes in their roles' folders, the search, the rows picked.</summary>
    public MixesList List { get; }

    /// <summary>Reads the mixes, the groups and the ingredients again, and merges them into the list and every open form.</summary>
    public override ScreenCommand LoadCommand { get; }

    /// <summary>Never enabled: a mix is added in RMS.</summary>
    public override ScreenCommand NewCommand { get; }

    private IReadOnlyList<ComponentGroup> _groupRows = [];

    /// <summary>The component groups, in their order, as the last load read them: what a mix's lines are divided into.</summary>
    public IReadOnlyList<ComponentGroup> Groups
    {
        get => _groupRows;
        private set => RaiseAndSetIfChanged(ref _groupRows, value);
    }

    /// <summary>The ingredient's category in RMS; empty for one RMS no longer lists.</summary>
    internal string CategoryOf(int ingredientId) => _categories.GetValueOrDefault(ingredientId, string.Empty);

    protected override RecordList ViewList => List;

    protected override MixForm NewForm() => new(this, _recipes, _parts, _logger);

    private async Task LoadAsync()
    {
        var mixes = await _recipes.GetMixesAsync(CancellationToken.None);
        var ingredients = await _recipes.GetIngredientsAsync(CancellationToken.None);
        var groups = await _groups.GetAllAsync(CancellationToken.None);
        var versions = await _parts.GetVersionsAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Groups = groups;
                _categories = ingredients.ToDictionary(i => i.Id, i => i.Category);
                List.TakeRows(mixes);
            });
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load, versions);
            }
        });
        foreach (var (form, load) in loads)
        {
            await form.EndLoadAsync(load);
        }

        OpenRecordWaiting();
    }

    /// <summary>A mix picked in the list: its tab, or the preview tab.</summary>
    private void OpenFromList(RmsMix mix, bool keep = false) => OpenInTab(mix.Id, keep, form => form.Pick(mix));

    /// <summary>
    /// IRecordOpener: the mix in the view's address (Back, Forward, Find), shown as a pick in the list shows it, the search
    /// cleared if it hides the mix. A list that doesn't hold it yet opens it at the end of the next load.
    /// </summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(m => m.Id == id) is not { } mix)
        {
            RecordToOpen = id;
            return;
        }

        if (List.VisibleRows.All(m => m.Id != id))
        {
            List.SearchText = string.Empty;
        }

        OpenFromList(mix);
    }

    /// <summary>The Vim command line's <c>:e name</c>: opens the mix the name means best, as an address would.</summary>
    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, m => m.Name, text) is not { } mix)
        {
            return false;
        }

        OpenRecord(mix.Id);
        return true;
    }

    // What the list asks of the view (IMixesListHost), on top of what any record view's list asks (RecordViewState).
    RmsMix? IMixesListHost.SelectedRow => Form?.SelectedRow;

    void IMixesListHost.Pick(RmsMix mix) => OpenFromList(mix);

    void IMixesListHost.KeepOpen(RmsMix mix) => OpenFromList(mix, keep: true);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            List.Dispose();
        }

        base.Dispose(disposing);
    }
}
