using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Prepare;

/// <summary>
/// The Prepare screen: a worksheet of mixes to weigh, from mixes picked with their batches, a product and how many of it,
/// or a saved plan (the last two planned here, over the copy of RMS's recipes), or a plan the Plan screen sends
/// (<see cref="TakePlanAsync"/>). The worksheet shows each mix's lines in the groups they're weighed into; Record Packs
/// saves its packs, each with a number, and opens their weighing sheet and labels to print. As the WPF app's Prepare screen, in TinapayanRMS's window. The worksheet lives as
/// long as the window, so it's there when the screen is shown again.
/// </summary>
public sealed partial class PrepareState : ScreenState, IPrintScreen, IDisposable
{
    private const string EmptySummary = "Nothing on the worksheet yet. Pick where it comes from on the left.";
    private readonly IRecipeCopyRepository _recipes;
    private readonly ISavedPlanRepository _savedPlans;
    private readonly IMixLinePartRepository _parts;
    private readonly IPackRepository _packs;
    private readonly TimeProvider _clock;
    private readonly Subject<PrepSession> _printRequests = new();
    private IReadOnlyList<ComponentGroup> _groups = [];
    private MixDivider _divider = new([]);
    private Dictionary<int, decimal> _batchWeightOf = [];
    private PlanningData _planning = PlanningData.Empty;

    // The worksheet: its mixes, where they came from, and what that's called on the session.
    private readonly List<WorksheetMix> _worksheet = [];
    private PrepSource _worksheetSource = PrepSource.Mixes;
    private string _description = string.Empty;
    private DateOnly? _forDate;

    public PrepareState(
        IRecipeCopyRepository recipes,
        ISavedPlanRepository savedPlans,
        IMixLinePartRepository parts,
        IPackRepository packs,
        TimeProvider clock,
        ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _savedPlans = savedPlans;
        _parts = parts;
        _packs = packs;
        _clock = clock;
        _selectedSource = Sources[0];
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        AddMixCommand = new ScreenCommand(() => RunSafelyAsync(AddMixAsync), () => MixToAdd is not null);
        PlanProductCommand = new ScreenCommand(() => RunSafelyAsync(PlanProductAsync), () => ProductToPlan is not null && UnitsToPlan > 0);
        UsePlanCommand = new ScreenCommand(() => RunSafelyAsync(UsePlanAsync), () => PlanToUse is not null);
        RemoveMixCommand = new ScreenCommand(() => RunSafelyAsync(RemoveMix), () => SelectedLine is not null);
        ClearCommand = new ScreenCommand(() => RunSafelyAsync(ClearWorksheet), () => _worksheet.Count > 0);
        RecordCommand = new ScreenCommand(RecordWithConfirmationAsync, () => _worksheet.Count > 0);
        StartSchedules();
        PrintCommand = ScreenCommand.Of(() => _printRequests.OnNext(LastRecorded!), () => LastRecorded is not null);
    }

    public IReadOnlyList<SourceOption> Sources { get; } =
    [
        new(PrepSource.Mixes, "Mixes I pick"),
        new(PrepSource.Product, "A product"),
        new(PrepSource.Plan, "A saved plan"),
        new(PrepSource.Schedule, "A schedule's Batch Sheets"),
    ];

    private SourceOption _selectedSource;

    /// <summary>Where the worksheet comes from: which of the three pickers shows.</summary>
    public SourceOption SelectedSource
    {
        get => _selectedSource;
        set => RaiseAndSetIfChanged(ref _selectedSource, value);
    }

    private IReadOnlyList<MixOption> _mixes = [];

    /// <summary>RMS's mixes, to pick from.</summary>
    public IReadOnlyList<MixOption> Mixes
    {
        get => _mixes;
        private set => RaiseAndSetIfChanged(ref _mixes, value);
    }

    private MixOption? _mixToAdd;

    public MixOption? MixToAdd
    {
        get => _mixToAdd;
        set => RaiseAndSetIfChanged(ref _mixToAdd, value);
    }

    private int _batchesToAdd = 1;

    /// <summary>The whole batches of the mix to add; with <see cref="AddHalfBatch"/>, a half one on top.</summary>
    public int BatchesToAdd
    {
        get => _batchesToAdd;
        set => RaiseAndSetIfChanged(ref _batchesToAdd, value);
    }

    private bool _addHalfBatch;

    public bool AddHalfBatch
    {
        get => _addHalfBatch;
        set => RaiseAndSetIfChanged(ref _addHalfBatch, value);
    }

    private IReadOnlyList<RmsProduct> _products = [];

    /// <summary>The products in the copy of RMS, to plan one.</summary>
    public IReadOnlyList<RmsProduct> Products
    {
        get => _products;
        private set => RaiseAndSetIfChanged(ref _products, value);
    }

    private RmsProduct? _productToPlan;

    public RmsProduct? ProductToPlan
    {
        get => _productToPlan;
        set => RaiseAndSetIfChanged(ref _productToPlan, value);
    }

    private int _unitsToPlan = 1;

    /// <summary>How many sellable units of the product to make: pieces, or boxes for a box.</summary>
    public int UnitsToPlan
    {
        get => _unitsToPlan;
        set => RaiseAndSetIfChanged(ref _unitsToPlan, value);
    }

    private bool _halfBatches;

    /// <summary>Plan a half batch where one is enough, as the Plan screen's own choice does.</summary>
    public bool HalfBatches
    {
        get => _halfBatches;
        set => RaiseAndSetIfChanged(ref _halfBatches, value);
    }

    private IReadOnlyList<PlanOption> _plans = [];

    /// <summary>The plans saved on the Plan screen, the newest first.</summary>
    public IReadOnlyList<PlanOption> Plans
    {
        get => _plans;
        private set => RaiseAndSetIfChanged(ref _plans, value);
    }

    private PlanOption? _planToUse;

    public PlanOption? PlanToUse
    {
        get => _planToUse;
        set => RaiseAndSetIfChanged(ref _planToUse, value);
    }

    private IReadOnlyList<WorksheetMixSection> _sections = [];

    /// <summary>The worksheet: each mix, in its order, with its lines in the groups they're weighed into.</summary>
    public IReadOnlyList<WorksheetMixSection> Sections
    {
        get => _sections;
        private set => RaiseAndSetIfChanged(ref _sections, value);
    }

    /// <summary>Every line of the worksheet, mix after mix and group after group.</summary>
    public IReadOnlyList<WorksheetLineRow> Lines => [.. Sections.SelectMany(m => m.Groups).SelectMany(g => g.Lines)];

    private WorksheetLineRow? _selectedLine;

    /// <summary>The line picked: Remove Mix takes its mix off the worksheet.</summary>
    public WorksheetLineRow? SelectedLine
    {
        get => _selectedLine;
        set => RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private string _worksheetTitle = "Worksheet";

    /// <summary>What the worksheet is for, as its session will say: "Saturday", "Pandesal × 300", or the mixes picked.</summary>
    public string WorksheetTitle
    {
        get => _worksheetTitle;
        private set => RaiseAndSetIfChanged(ref _worksheetTitle, value);
    }

    private string _summary = EmptySummary;

    /// <summary>"3 mixes · 12 packs".</summary>
    public string Summary
    {
        get => _summary;
        private set => RaiseAndSetIfChanged(ref _summary, value);
    }

    private string? _blockedNote;

    /// <summary>What keeps the worksheet from being recorded: no groups, or lines split into more than the recipe has; null when nothing does.</summary>
    public string? BlockedNote
    {
        get => _blockedNote;
        private set => RaiseAndSetIfChanged(ref _blockedNote, value);
    }

    private string? _issuesNote;

    /// <summary>What the planning noted (a product with no recipe, say); null when it noted nothing.</summary>
    public string? IssuesNote
    {
        get => _issuesNote;
        private set => RaiseAndSetIfChanged(ref _issuesNote, value);
    }

    private PrepSession? _lastRecorded;

    /// <summary>The session Record Packs saved last, with its packs' numbers: what its printout prints.</summary>
    public PrepSession? LastRecorded
    {
        get => _lastRecorded;
        private set => RaiseAndSetIfChanged(ref _lastRecorded, value);
    }

    /// <summary>Reads the mixes and products from the copy of RMS, the saved plans, and the groups and the mixes' division.</summary>
    public ScreenCommand LoadCommand { get; }

    /// <summary>Puts the picked mix on the worksheet in the batches given, in place of its batches there if it's on it already.</summary>
    public ScreenCommand AddMixCommand { get; }

    /// <summary>Plans the product's units, and makes the worksheet what's planned.</summary>
    public ScreenCommand PlanProductCommand { get; }

    /// <summary>Plans the saved plan as it was saved, and makes the worksheet what's planned.</summary>
    public ScreenCommand UsePlanCommand { get; }

    /// <summary>Takes the picked line's mix off the worksheet.</summary>
    public ScreenCommand RemoveMixCommand { get; }

    public ScreenCommand ClearCommand { get; }

    /// <summary>Saves the worksheet's packs once confirmed, then opens their printout.</summary>
    public ScreenCommand RecordCommand { get; }

    /// <summary>Opens the printout of the packs recorded last again.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>
    /// A recorded session whose weighing sheet and labels are to be printed: after Record Packs, and Print. The window's
    /// ScreenLinks opens the Print dialog on them, whatever screen is showing by then.
    /// </summary>
    public IObservable<PrepSession> PrintRequests => _printRequests;

    private async Task LoadAsync()
    {
        await ReadDivisionAsync();
        ShowWorksheet();
        var mixes = await _recipes.GetMixesAsync(CancellationToken.None);
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var plans = await _savedPlans.GetAllAsync(CancellationToken.None);
        _batchWeightOf = mixes.ToDictionary(m => m.Id, m => m.BatchWeight);
        _planning = await _recipes.GetPlanningDataAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            var (mix, product, plan) = (MixToAdd?.Id, ProductToPlan?.Id, PlanToUse?.Plan.Id);
            Mixes = [.. mixes.Select(m => new MixOption(m))];
            Products = [.. products.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
            Plans = [.. plans.Select(p => new PlanOption(p))];
            MixToAdd = Mixes.FirstOrDefault(m => m.Id == mix);
            ProductToPlan = Products.FirstOrDefault(p => p.Id == product);
            PlanToUse = Plans.FirstOrDefault(p => p.Plan.Id == plan);
        });
        await LoadSchedulesAsync();
    }

    private async Task ReadDivisionAsync()
    {
        var division = await _parts.GetDivisionAsync(CancellationToken.None);
        _groups = division.Groups;
        _divider = new MixDivider(division.Parts);
    }

    /// <summary>
    /// Makes the worksheet the plan the Plan screen worked out (its Weigh this Plan), called <paramref name="description"/>,
    /// for <paramref name="forDate"/>. The mixes' batch weights, which a made ingredient's parts are scaled by, are read
    /// for it, as this screen may not have loaded yet.
    /// </summary>
    public Task TakePlanAsync(PlanSheet plan, string description, DateOnly? forDate) => RunSafelyAsync(async () =>
    {
        _batchWeightOf = (await _recipes.GetMixesAsync(CancellationToken.None)).ToDictionary(m => m.Id, m => m.BatchWeight);
        ShowPlan(plan, PrepSource.Plan, description, forDate);
        await ReadDivisionAsync();
        ShowWorksheet();
    });

    private async Task AddMixAsync()
    {
        if (MixToAdd is not { } picked)
        {
            return;
        }

        var batches = BatchesToAdd + (AddHalfBatch ? 0.5m : 0m);
        var mix = WorksheetRules.FromMix(await _recipes.GetMixAsync(picked.Id, CancellationToken.None), batches);
        if (_worksheetSource != PrepSource.Mixes)
        {
            StartWorksheet(PrepSource.Mixes, null);
        }

        var index = _worksheet.FindIndex(m => m.SubAssemblyId == mix.SubAssemblyId);
        if (index >= 0)
        {
            _worksheet[index] = mix;
        }
        else
        {
            _worksheet.Add(mix);
        }

        _description = MixesPicked();
        await ReadDivisionAsync();
        ShowWorksheet();
        SuccessMessage = $"{mix.Name} is on the worksheet: {BatchText.Of(batches)}.";
    }

    private async Task PlanProductAsync()
    {
        if (ProductToPlan is not { } product)
        {
            return;
        }

        var plan = PlanSheetBuilder.Build([(product.Id, UnitsToPlan)], _planning, HalfBatches);
        ShowPlan(plan, PrepSource.Product, string.Create(CultureInfo.CurrentCulture, $"{product.Name} × {UnitsToPlan:#,0}"), null);
        await ReadDivisionAsync();
        ShowWorksheet();
    }

    private async Task UsePlanAsync()
    {
        if (PlanToUse is not { } option)
        {
            return;
        }

        var plan = PlanSheetBuilder.Build([.. option.Plan.Lines.Select(l => (l.ProductId, l.Units))], _planning, option.Plan.HalfBatches);
        ShowPlan(plan, PrepSource.Plan, option.Label, option.Plan.MakeOn);
        await ReadDivisionAsync();
        ShowWorksheet();
    }

    /// <summary>Makes the worksheet what was planned, with what the plan noted about it.</summary>
    private void ShowPlan(PlanSheet plan, PrepSource source, string description, DateOnly? forDate)
    {
        StartWorksheet(source, forDate);
        _worksheet.AddRange(WorksheetRules.FromPlan(plan, _batchWeightOf));
        _description = description;
        IssuesNote = plan.Notes.Count == 0 ? null : $"The plan noted: {string.Join(" ", plan.Notes)}";
        SuccessMessage = _worksheet.Count == 0
            ? $"Nothing to weigh was planned for {description}."
            : $"The worksheet is {description}: {_worksheet.Count} {(_worksheet.Count == 1 ? "mix" : "mixes")}.";
    }

    private void StartWorksheet(PrepSource source, DateOnly? forDate)
    {
        _worksheet.Clear();
        _worksheetSheets.Clear();
        _worksheetSource = source;
        _forDate = forDate;
        _description = string.Empty;
        IssuesNote = null;
    }

    private string MixesPicked() => string.Join(", ", _worksheet.Select(m => $"{m.Name} × {BatchText.Of(m.Batches)}"));

    private void RemoveMix()
    {
        if (SelectedLine is not { } line || line.MixIndex >= _worksheet.Count)
        {
            return;
        }

        var name = _worksheet[line.MixIndex].Name;
        _worksheet.RemoveAt(line.MixIndex);
        if (_worksheetSource == PrepSource.Mixes)
        {
            _description = MixesPicked();
        }

        ShowWorksheet();
        SuccessMessage = $"{name} was taken off the worksheet.";
    }

    private void ClearWorksheet()
    {
        StartWorksheet(PrepSource.Mixes, null);
        ShowWorksheet();
    }

    /// <summary>The worksheet's lines in their mixes and groups as the mixes are divided now, its packs counted, what keeps it from being recorded named.</summary>
    private void ShowWorksheet()
    {
        var packs = 0;
        List<(string Mix, MixDivision Division)> divisions = [];
        List<WorksheetMixSection> sections = [];
        for (var m = 0; m < _worksheet.Count; m++)
        {
            var mix = _worksheet[m];
            var mixTitle = MixTitleOf(mix);
            var division = _divider.Divide(mix.SubAssemblyId, mix.LinesPerBatch, mix.PartScale, _groups);
            var index = m;
            sections.Add(new WorksheetMixSection(
                m,
                mixTitle,
                [
                    .. division.Groups.Select(g =>
                    {
                        var groupTitle = string.Create(CultureInfo.CurrentCulture, $"{g.Group.Name} · {g.Lines.Sum(l => l.Grams):#,0.#} g a batch");
                        return new WorksheetGroupSection(
                            groupTitle,
                            g.Lines.Select(l => new WorksheetLineRow(index, mixTitle, groupTitle, l.Ingredient, l.Grams, l.Grams * mix.Batches)));
                    }),
                ]));
            packs += (int)decimal.Ceiling(mix.Batches) * division.Groups.Count;
            divisions.Add((mix.Name, division));
        }

        SelectedLine = null;
        Sections = sections;
        RaisePropertyChanged(nameof(Lines));
        WorksheetTitle = _worksheet.Count == 0 ? "Worksheet" : $"Worksheet: {_description}";
        Summary = _worksheet.Count == 0
            ? EmptySummary
            : $"{_worksheet.Count} {(_worksheet.Count == 1 ? "mix" : "mixes")} · {packs} {(packs == 1 ? "pack" : "packs")}";
        BlockedNote = _worksheet.Count > 0 && _groups.Count == 0
            ? "There are no groups to weigh into. Add one on the Groups screen first."
            : WorksheetRules.OverSplitNote(divisions);
    }

    private Task RecordWithConfirmationAsync() =>
        BlockedNote is { } note
            ? RunSafelyAsync(() => Task.FromException(new BusinessRuleException(note)))
            : RunWithConfirmationAsync($"Record {Summary}? Each pack gets a number and a label.", RecordAsync);

    /// <summary>
    /// Saves the session, its packs made from the groups and the mixes' division as they are at this moment (another PC may
    /// have changed them since the worksheet was shown), then empties the worksheet.
    /// </summary>
    private async Task RecordAsync()
    {
        await ReadDivisionAsync();
        var session = WorksheetRules.SessionFor(
            _worksheet, _divider, _groups, _clock.GetLocalNow().DateTime, _worksheetSource, _description, _forDate);
        var fingerprints = await _recipes.GetMixFingerprintsAsync(CancellationToken.None);
        foreach (var pack in session.Packs)
        {
            pack.RecipeFingerprint = pack.RmsSubAssemblyId is { } mix ? fingerprints.GetValueOrDefault(mix) : null;
            foreach (var line in pack.Lines)
            {
                line.TolerancePercent = _planning.Tolerances.TryGetValue(line.RmsIngredientId, out var tolerance) ? tolerance : null;
            }
        }

        await _packs.RecordAsync(session, CancellationToken.None);
        LastRecorded = session;
        ClearWorksheet();
        await LoadSchedulesAsync();
        var (first, last) = (session.Packs.Min(p => p.Id), session.Packs.Max(p => p.Id));
        SuccessMessage = session.Packs.Count == 1
            ? $"Recorded 1 pack, number #{first}."
            : $"Recorded {session.Packs.Count} packs, numbered #{first} to #{last}.";
        _printRequests.OnNext(session);
    }

    public void Dispose()
    {
        _printRequests.Dispose();
        _sheetRequests.Dispose();
    }
}
