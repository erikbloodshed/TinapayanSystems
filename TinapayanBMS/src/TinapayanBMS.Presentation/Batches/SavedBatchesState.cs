using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Batches;

/// <summary>
/// The Batches screen's Saved tab: the batches saved by name (<see cref="List"/>) beside a strip of tabs, each a saved
/// batch's form (<see cref="SavedBatchForm"/>): its name, the mix it's made of, how many of the mix's batches one of it is,
/// and the products sharing it, laid out in its kits and each product's share for as many batches as typed, to print as a
/// kit sheet. TinapayanRMS's Saved tab (2026-12-07), brought here when RMS dropped it.
/// </summary>
public sealed class SavedBatchesState : RecordViewState<SavedBatchForm>, ISavedBatchesListHost, IPrintScreen
{
    private readonly ISavedBatchRepository _batches;
    private readonly IRecipeCopyRepository _recipes;
    private readonly IMixLinePartRepository _parts;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Subject<KitSheet> _printRequests = new();

    public SavedBatchesState(
        ISavedBatchRepository batches, IRecipeCopyRepository recipes, IMixLinePartRepository parts, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _batches = batches;
        _recipes = recipes;
        _parts = parts;
        _clock = clock;
        _logger = logger;
        List = new SavedBatchesList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));
        PrintCommand = new ScreenCommand(() => Form?.PrintCommand.ExecuteAsync() ?? Task.CompletedTask, () => Form?.PrintCommand.CanExecute() == true);
    }

    public SavedBatchesList List { get; }

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    /// <summary>IPrintScreen, for the Vim keys' <c>:print</c>: the kit sheet of the batch in the tab showing, as its Print does.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>A kit sheet to print: ScreenLinks opens the Print dialog on it.</summary>
    public IObservable<KitSheet> PrintRequests => _printRequests;

    private IReadOnlyList<BatchRecipe> _recipeRows = [];

    /// <summary>Every mix a production product uses, with its products and what each adds: what a batch is made of.</summary>
    public IReadOnlyList<BatchRecipe> Recipes
    {
        get => _recipeRows;
        private set => RaiseAndSetIfChanged(ref _recipeRows, value);
    }

    private DivisionData _division = new([], []);

    /// <summary>The groups, in their order, and every mix's division, as the last load read them: the kits.</summary>
    internal DivisionData Division
    {
        get => _division;
        private set
        {
            _division = value;
            Divider = new MixDivider(value.Parts);
        }
    }

    internal MixDivider Divider { get; private set; } = new([]);

    internal DateTime Now => _clock.GetLocalNow().DateTime;

    protected override RecordList ViewList => List;

    protected override SavedBatchForm NewForm() => new(this, _batches, _logger);

    /// <summary>The name of the saved batch, other than <paramref name="exceptId"/>, that holds the product for the mix; null when none does.</summary>
    internal string? HeldBy(int subAssemblyId, int productId, int exceptId) =>
        List.Rows.FirstOrDefault(b => b.Id != exceptId && b.RmsSubAssemblyId == subAssemblyId && b.Members.Any(m => m.RmsProductId == productId))?.Name;

    internal void Print(KitSheet sheet) => _printRequests.OnNext(sheet);

    private async Task LoadAsync()
    {
        var saved = await _batches.GetAllAsync(CancellationToken.None);
        var data = await _recipes.GetPlanningDataAsync(CancellationToken.None);
        var mixes = await _recipes.GetMixesAsync(CancellationToken.None);
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var division = await _parts.GetDivisionAsync(CancellationToken.None);
        var recipes = BatchRules.RecipesOf(data, mixes, products.Where(p => p.Stage == RmsStages.Production).Select(p => p.Id).ToHashSet());
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Recipes = recipes;
                Division = division;
                List.TakeRows(saved);
            });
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

    private void OpenFromList(SavedBatch batch, bool keep = false) => OpenInTab(batch.Id, keep, form => form.Pick(batch));

    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(b => b.Id == id) is not { } batch)
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(batch);
    }

    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, b => b.Name, text) is not { } batch)
        {
            return false;
        }

        OpenRecord(batch.Id);
        return true;
    }

    /// <summary>Deletes a saved batch once it's confirmed.</summary>
    internal Task DeleteAsync(SavedBatch batch, SavedBatchForm? asker) =>
        DeleteRecordAsync(batch.Id, asker, $"Delete the saved batch {batch.Name}?", () => _batches.DeleteAsync(batch.Id, CancellationToken.None));

    SavedBatch? ISavedBatchesListHost.SelectedRow => Form?.SelectedRow;

    void ISavedBatchesListHost.Pick(SavedBatch batch) => OpenFromList(batch);

    void ISavedBatchesListHost.KeepOpen(SavedBatch batch) => OpenFromList(batch, keep: true);

    void ISavedBatchesListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task ISavedBatchesListHost.DeleteAsync(SavedBatch batch) => DeleteAsync(batch, Form);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _printRequests.Dispose();
        }

        base.Dispose(disposing);
    }
}
