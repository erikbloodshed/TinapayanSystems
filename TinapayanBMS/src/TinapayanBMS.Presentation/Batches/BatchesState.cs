using System.Reactive.Subjects;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Batches;

/// <summary>
/// The Batches screen's Worked Out tab: every batch the production-stage products make (BatchRules.Of), a mix with what a
/// product puts on top of it, shared by the products that put in the same; and the batch picked laid out in its kits for
/// as many batches as typed (never saved), to print as a kit sheet. TinapayanRMS's Batches screen (2026-12-05), brought here
/// when RMS dropped it (2026-12-07). Its kits are the component groups, so a line's kit is changed on the Mixes screen, not
/// here.
/// </summary>
public sealed class BatchesState : ScreenState, IPrintScreen, IDisposable
{
    private readonly IRecipeCopyRepository _recipes;
    private readonly IMixLinePartRepository _parts;
    private readonly TimeProvider _clock;
    private readonly Subject<KitSheet> _printRequests = new();
    private IReadOnlyList<Batch> _all = [];
    private DivisionData _division = new([], []);
    private MixDivider _divider = new([]);
    private BatchKits? _kits;

    public BatchesState(IRecipeCopyRepository recipes, IMixLinePartRepository parts, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _parts = parts;
        _clock = clock;
        // Runs each time the page opens (ScreenBase), so a division saved on Mixes or a sync shows.
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        PrintCommand = ScreenCommand.Of(() => _printRequests.OnNext(SheetOf(Selected!, _kits!)), () => Selected is not null && _kits is { Kits.Count: > 0 });
    }

    public ScreenCommand LoadCommand { get; }

    /// <summary>Print Kit Sheet: the picked batch's kits for the batches typed, a table for each, to weigh against.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>A kit sheet to print: ScreenLinks opens the Print dialog on it.</summary>
    public IObservable<KitSheet> PrintRequests => _printRequests;

    private string _search = string.Empty;

    /// <summary>Narrows the list to the batches whose name, role or products hold it.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (RaiseAndSetIfChanged(ref _search, value ?? string.Empty))
            {
                Filter();
            }
        }
    }

    private IReadOnlyList<Batch> _rows = [];

    /// <summary>The batches the search leaves, by role, then mix, each mix's plain batch first.</summary>
    public IReadOnlyList<Batch> Rows
    {
        get => _rows;
        private set => RaiseAndSetIfChanged(ref _rows, value);
    }

    private Batch? _selected;

    /// <summary>The batch picked, kept across reads by its key; the first in the list until one is.</summary>
    public Batch? Selected
    {
        get => _selected;
        private set => RaiseAndSetIfChanged(ref _selected, value);
    }

    private decimal _batchCount = 1m;

    /// <summary>How many batches the kits are for: whole ones, or a half on top. Never saved.</summary>
    public decimal BatchCount
    {
        get => _batchCount;
        set
        {
            if (RaiseAndSetIfChanged(ref _batchCount, value))
            {
                LayOut();
            }
        }
    }

    private string _caption = string.Empty;

    /// <summary>"Dough · 1,790 g a batch · Made for Ube Pandesal, Ube Roll".</summary>
    public string Caption
    {
        get => _caption;
        private set => RaiseAndSetIfChanged(ref _caption, value);
    }

    private IReadOnlyList<KitSection> _kitSections = [];

    /// <summary>The picked batch's kits for <see cref="BatchCount"/> batches, in the groups' order.</summary>
    public IReadOnlyList<KitSection> Kits
    {
        get => _kitSections;
        private set => RaiseAndSetIfChanged(ref _kitSections, value);
    }

    private string? _kitsNote;

    /// <summary>What's wrong with the kits as laid out: batches that can't be weighed, lines split into more than the recipe has.</summary>
    public string? KitsNote
    {
        get => _kitsNote;
        private set => RaiseAndSetIfChanged(ref _kitsNote, value);
    }

    /// <summary>A row's click: the batch is laid out in its kits.</summary>
    public void Pick(Batch batch)
    {
        Selected = batch;
        LayOut();
    }

    private async Task ReadAsync()
    {
        var data = await _recipes.GetPlanningDataAsync(CancellationToken.None);
        var mixes = await _recipes.GetMixesAsync(CancellationToken.None);
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var division = await _parts.GetDivisionAsync(CancellationToken.None);
        _all = BatchRules.Of(data, mixes, products.Where(p => p.Stage == RmsStages.Production).Select(p => p.Id).ToHashSet());
        _division = division;
        _divider = new MixDivider(division.Parts);
        Filter();
    }

    private void Filter()
    {
        var text = Search.Trim();
        Rows = text.Length == 0
            ? _all
            : [.. _all.Where(b => b.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || b.Role.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || b.Products.Any(p => p.Contains(text, StringComparison.CurrentCultureIgnoreCase)))];
        Selected = Rows.FirstOrDefault(b => b.Key == Selected?.Key) ?? (Rows.Count > 0 ? Rows[0] : null);
        LayOut();
    }

    /// <summary>The picked batch's kits for the batches typed, as the mix is divided now.</summary>
    private void LayOut()
    {
        _kits = null;
        Kits = [];
        KitsNote = null;
        if (Selected is not { } batch)
        {
            Caption = string.Empty;
            return;
        }

        Caption = $"{batch.Role} · {KitSheets.Grams(batch.BatchWeight)} a batch · Made for {string.Join(", ", batch.Products)}";
        if (_division.Groups.Count == 0)
        {
            KitsNote = "There are no groups to weigh into. Add one on the Groups screen first.";
            return;
        }

        try
        {
            _kits = BatchRules.KitsFor(batch, BatchCount, _divider, _division.Groups);
        }
        catch (BusinessRuleException failure)
        {
            KitsNote = failure.Message;
            return;
        }

        Kits = KitSheets.SectionsOf(_kits);
        KitsNote = _kits.OverSplitNote;
    }

    private KitSheet SheetOf(Batch batch, BatchKits kits) => new(
        batch.Name,
        $"{batch.Role} · {KitSheets.BatchesText(BatchCount)} · {KitSheets.Grams(batch.BatchWeight * BatchCount)} · Made for {string.Join(", ", batch.Products)}",
        KitSheets.TablesOf(kits),
        kits.OverSplitNote is { } note ? [note] : [],
        _clock.GetLocalNow().DateTime);

    public void Dispose() => _printRequests.Dispose();
}
