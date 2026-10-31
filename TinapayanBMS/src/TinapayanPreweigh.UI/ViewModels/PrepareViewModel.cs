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
/// The Prepare screen: a worksheet of mixes to weigh, from mixes picked with their batches, a product and how many of it,
/// or a Production Plan saved in RMS (the last two planned by RMS, as its Production Plan screen plans them). The worksheet
/// shows each mix's lines in the groups they're weighed into; Record Packs saves its packs, each with a number, and opens
/// their weighing sheet and labels to print.
/// </summary>
public sealed class PrepareViewModel : ViewModelBase
{
    private readonly IRmsRecipeSource _rms;
    private readonly IComponentGroupRepository _groupRepository;
    private readonly IGroupAssignmentRepository _assignmentRepository;
    private readonly IPackRepository _packs;
    private readonly TimeProvider _clock;

    private IReadOnlyList<ComponentGroup> _groups = [];
    private GroupResolver _resolver = new([]);
    private Dictionary<int, int> _categoryOf = [];

    // The worksheet: its mixes, where they came from, and what that's called on the session.
    private readonly List<WorksheetMix> _worksheet = [];
    private PrepSource _worksheetSource = PrepSource.Mixes;
    private string _description = string.Empty;
    private DateOnly? _forDate;

    public PrepareViewModel(
        IRmsRecipeSource rms,
        IComponentGroupRepository groups,
        IGroupAssignmentRepository assignments,
        IPackRepository packs,
        TimeProvider clock,
        ILogger logger)
        : base(logger)
    {
        _rms = rms;
        _groupRepository = groups;
        _assignmentRepository = assignments;
        _packs = packs;
        _clock = clock;
        _selectedSource = Sources[0];

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(LoadAsync));
        AddMixCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(AddMixAsync), this.WhenAnyValue(vm => vm.MixToAdd).Select(mix => mix is not null));
        PlanProductCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(PlanProductAsync),
            this.WhenAnyValue(vm => vm.ProductToPlan, vm => vm.UnitsToPlan, (product, units) => product is not null && units > 0));
        UsePlanCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(UsePlanAsync), this.WhenAnyValue(vm => vm.PlanToUse).Select(plan => plan is not null));
        RemoveMixCommand = ReactiveCommand.Create(RemoveMix, this.WhenAnyValue(vm => vm.SelectedLine).Select(line => line is not null));

        var hasWorksheet = this.WhenAnyValue(vm => vm.Summary).Select(_ => _worksheet.Count > 0);
        ClearCommand = ReactiveCommand.Create(ClearWorksheet, hasWorksheet);
        RecordCommand = ReactiveCommand.CreateFromTask(RecordWithConfirmationAsync, hasWorksheet);
        PrintCommand = ReactiveCommand.CreateFromTask(
            () => LastRecorded is { } session ? RunSafelyAsync(async () => await ShowPrintout.Handle(session)) : Task.CompletedTask,
            this.WhenAnyValue(vm => vm.LastRecorded).Select(session => session is not null));
    }

    public IReadOnlyList<SourceOption> Sources { get; } =
    [
        new(PrepSource.Mixes, "Mixes I pick"),
        new(PrepSource.Product, "A product"),
        new(PrepSource.Plan, "A saved Production Plan"),
    ];

    private SourceOption _selectedSource;
    public SourceOption SelectedSource
    {
        get => _selectedSource;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedSource, value);
            this.RaisePropertyChanged(nameof(IsMixesSource));
            this.RaisePropertyChanged(nameof(IsProductSource));
            this.RaisePropertyChanged(nameof(IsPlanSource));
        }
    }

    public bool IsMixesSource => SelectedSource.Source == PrepSource.Mixes;

    public bool IsProductSource => SelectedSource.Source == PrepSource.Product;

    public bool IsPlanSource => SelectedSource.Source == PrepSource.Plan;

    /// <summary>RMS's mixes, to pick from.</summary>
    public ObservableCollection<MixRow> Mixes { get; } = [];

    private MixRow? _mixToAdd;
    public MixRow? MixToAdd
    {
        get => _mixToAdd;
        set => this.RaiseAndSetIfChanged(ref _mixToAdd, value);
    }

    private long _batchesToAdd = 1;
    /// <summary>The whole batches of the mix to add; with <see cref="AddHalfBatch"/>, a half one on top.</summary>
    public long BatchesToAdd
    {
        get => _batchesToAdd;
        set => this.RaiseAndSetIfChanged(ref _batchesToAdd, value);
    }

    private bool _addHalfBatch;
    public bool AddHalfBatch
    {
        get => _addHalfBatch;
        set => this.RaiseAndSetIfChanged(ref _addHalfBatch, value);
    }

    /// <summary>RMS's products, to plan one.</summary>
    public ObservableCollection<RmsProduct> Products { get; } = [];

    private RmsProduct? _productToPlan;
    public RmsProduct? ProductToPlan
    {
        get => _productToPlan;
        set => this.RaiseAndSetIfChanged(ref _productToPlan, value);
    }

    private long _unitsToPlan = 1;
    /// <summary>How many sellable units of the product to make: pieces, or boxes for a box.</summary>
    public long UnitsToPlan
    {
        get => _unitsToPlan;
        set => this.RaiseAndSetIfChanged(ref _unitsToPlan, value);
    }

    private bool _halfBatches;
    /// <summary>Let RMS plan a half batch where one is enough, as its Production Plan's own choice does.</summary>
    public bool HalfBatches
    {
        get => _halfBatches;
        set => this.RaiseAndSetIfChanged(ref _halfBatches, value);
    }

    /// <summary>The Production Plans saved in RMS, the newest first, as RMS lists them.</summary>
    public ObservableCollection<PlanOption> Plans { get; } = [];

    private PlanOption? _planToUse;
    public PlanOption? PlanToUse
    {
        get => _planToUse;
        set => this.RaiseAndSetIfChanged(ref _planToUse, value);
    }

    /// <summary>The worksheet's lines, under their mix and then their group.</summary>
    public ObservableCollection<WorksheetLineRow> Lines { get; } = [];

    private WorksheetLineRow? _selectedLine;
    public WorksheetLineRow? SelectedLine
    {
        get => _selectedLine;
        set => this.RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private string _worksheetTitle = "Worksheet";
    /// <summary>What the worksheet is for, as its session will say: "Saturday", "Pandesal × 300", or the mixes picked.</summary>
    public string WorksheetTitle
    {
        get => _worksheetTitle;
        private set => this.RaiseAndSetIfChanged(ref _worksheetTitle, value);
    }

    private string _summary = "Nothing on the worksheet yet. Pick where it comes from on the left.";
    /// <summary>"3 mixes · 12 packs".</summary>
    public string Summary
    {
        get => _summary;
        private set => this.RaiseAndSetIfChanged(ref _summary, value);
    }

    private string? _unassignedNote;
    /// <summary>The worksheet's ingredients in no group, by mix, which keep it from being recorded; null when there are none.</summary>
    public string? UnassignedNote
    {
        get => _unassignedNote;
        private set => this.RaiseAndSetIfChanged(ref _unassignedNote, value);
    }

    private string? _issuesNote;
    /// <summary>What RMS noted while planning (a product with no recipe, say); null when it noted nothing.</summary>
    public string? IssuesNote
    {
        get => _issuesNote;
        private set => this.RaiseAndSetIfChanged(ref _issuesNote, value);
    }

    private PrepSession? _lastRecorded;
    /// <summary>The session Record Packs saved last, with its packs' numbers: what Print prints.</summary>
    public PrepSession? LastRecorded
    {
        get => _lastRecorded;
        private set => this.RaiseAndSetIfChanged(ref _lastRecorded, value);
    }

    /// <summary>Input: a recorded session. The View opens its weighing sheet and labels to print.</summary>
    public Interaction<PrepSession, RxVoid> ShowPrintout { get; } = new();

    /// <summary>Reads the mixes, products, plans and ingredients from RMS, and the groups and assignments from the database.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Puts the picked mix on the worksheet in the batches given, in place of its batches there if it's on it already.</summary>
    public ReactiveCommand<RxVoid, RxVoid> AddMixCommand { get; }

    /// <summary>Asks RMS to plan the product's units, and makes the worksheet what it plans.</summary>
    public ReactiveCommand<RxVoid, RxVoid> PlanProductCommand { get; }

    /// <summary>Asks RMS to plan the saved plan as it was saved, and makes the worksheet what it plans.</summary>
    public ReactiveCommand<RxVoid, RxVoid> UsePlanCommand { get; }

    /// <summary>Takes the selected line's mix off the worksheet.</summary>
    public ReactiveCommand<RxVoid, RxVoid> RemoveMixCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> ClearCommand { get; }

    /// <summary>Saves the worksheet's packs once confirmed, then opens their printout.</summary>
    public ReactiveCommand<RxVoid, RxVoid> RecordCommand { get; }

    /// <summary>Opens the printout of the session recorded last again.</summary>
    public ReactiveCommand<RxVoid, RxVoid> PrintCommand { get; }

    private async Task LoadAsync()
    {
        await ReadGroupsAsync();
        ShowWorksheet();

        var mixes = await _rms.GetMixesAsync(CancellationToken.None);
        var products = await _rms.GetProductsAsync(CancellationToken.None);
        var plans = await _rms.GetPlansAsync(CancellationToken.None);
        var ingredients = await _rms.GetIngredientsAsync(CancellationToken.None);
        _categoryOf = ingredients.ToDictionary(i => i.Id, i => i.CategoryId);

        ApplyRefresh(() =>
        {
            var (mix, product, plan) = (MixToAdd?.Id, ProductToPlan?.Id, PlanToUse?.Plan.Id);
            Replace(Mixes, mixes.Select(MixRow.Of));
            Replace(Products, products.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase));
            Replace(Plans, plans.Select(p => new PlanOption(p)));
            MixToAdd = Mixes.FirstOrDefault(m => m.Id == mix);
            ProductToPlan = Products.FirstOrDefault(p => p.Id == product);
            PlanToUse = Plans.FirstOrDefault(p => p.Plan.Id == plan);
        });
    }

    private async Task ReadGroupsAsync()
    {
        _groups = await _groupRepository.GetAllAsync(CancellationToken.None);
        _resolver = new GroupResolver(await _assignmentRepository.GetAllAsync(CancellationToken.None));
    }

    private async Task AddMixAsync()
    {
        if (MixToAdd is not { } picked)
        {
            return;
        }

        var batches = BatchesToAdd + (AddHalfBatch ? 0.5m : 0m);
        var mix = WorksheetRules.FromMix(await _rms.GetMixAsync(picked.Id, CancellationToken.None), batches, _categoryOf);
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

        _description = string.Join(", ", _worksheet.Select(m => $"{m.Name} × {BatchText.Of(m.Batches)}"));
        await ReadGroupsAsync();
        ShowWorksheet();
        SuccessMessage = $"{mix.Name} is on the worksheet: {BatchText.Of(batches)}.";
    }

    private async Task PlanProductAsync()
    {
        if (ProductToPlan is not { } product)
        {
            return;
        }

        var plan = await _rms.PlanAsync([new RmsPlanOrder(product.Id, UnitsToPlan)], HalfBatches, CancellationToken.None);
        ShowPlan(plan, PrepSource.Product, string.Create(CultureInfo.CurrentCulture, $"{product.Name} × {UnitsToPlan:#,0}"), null);
        await ReadGroupsAsync();
        ShowWorksheet();
    }

    private async Task UsePlanAsync()
    {
        if (PlanToUse is not { } option)
        {
            return;
        }

        var plan = await _rms.PlanAsync(option.Plan.Lines, option.Plan.HalfBatches, CancellationToken.None);
        ShowPlan(plan, PrepSource.Plan, option.Label, option.Plan.MakeOn);
        await ReadGroupsAsync();
        ShowWorksheet();
    }

    /// <summary>Makes the worksheet what RMS planned, with what RMS noted about it.</summary>
    private void ShowPlan(RmsPlanResult plan, PrepSource source, string description, DateOnly? forDate)
    {
        StartWorksheet(source, forDate);
        _worksheet.AddRange(WorksheetRules.FromPlan(plan, _categoryOf));
        _description = description;
        IssuesNote = plan.Issues.Count == 0 ? null : $"TinapayanRMS noted: {string.Join(" ", plan.Issues)}";
        SuccessMessage = _worksheet.Count == 0
            ? $"TinapayanRMS planned nothing to weigh for {description}."
            : $"The worksheet is {description}: {_worksheet.Count} {(_worksheet.Count == 1 ? "mix" : "mixes")}.";
    }

    private void StartWorksheet(PrepSource source, DateOnly? forDate)
    {
        _worksheet.Clear();
        _worksheetSource = source;
        _forDate = forDate;
        _description = string.Empty;
        IssuesNote = null;
    }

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
            _description = string.Join(", ", _worksheet.Select(m => $"{m.Name} × {BatchText.Of(m.Batches)}"));
        }

        ShowWorksheet();
        ErrorMessage = null;
        SuccessMessage = $"{name} was taken off the worksheet.";
    }

    private void ClearWorksheet()
    {
        StartWorksheet(PrepSource.Mixes, null);
        ShowWorksheet();
    }

    /// <summary>The worksheet's lines in their mixes and groups as the assignments are now, its packs counted, its gaps named.</summary>
    private void ShowWorksheet()
    {
        Lines.Clear();
        var packs = 0;
        List<string> unassigned = [];
        for (var m = 0; m < _worksheet.Count; m++)
        {
            var mix = _worksheet[m];
            var mixSection = new ListSection(m, $"{mix.Name} · {BatchText.Of(mix.Batches)}");
            var split = _resolver.Split(mix.SubAssemblyId, mix.LinesPerBatch, _groups);
            for (var g = 0; g < split.Count; g++)
            {
                var (group, lines) = (split[g].Group, split[g].Lines);
                var groupSection = new ListSection(
                    g, group is null ? "Unassigned" : string.Create(CultureInfo.CurrentCulture, $"{group.Name} · {lines.Sum(l => l.Grams):#,0.#} g a batch"));
                foreach (var line in lines)
                {
                    Lines.Add(new WorksheetLineRow(m, mixSection, groupSection, line.Ingredient, line.Grams, line.Grams * mix.Batches));
                }
            }

            var batches = (int)decimal.Ceiling(mix.Batches);
            packs += batches * split.Count(s => s.Group is not null);
            var missing = split.Where(s => s.Group is null).SelectMany(s => s.Lines).Select(l => l.Ingredient).Distinct().ToList();
            if (missing.Count > 0)
            {
                unassigned.Add($"{mix.Name} ({string.Join(", ", missing)})");
            }
        }

        WorksheetTitle = _worksheet.Count == 0 ? "Worksheet" : $"Worksheet: {_description}";
        Summary = _worksheet.Count == 0
            ? "Nothing on the worksheet yet. Pick where it comes from on the left."
            : $"{_worksheet.Count} {(_worksheet.Count == 1 ? "mix" : "mixes")} · {packs} {(packs == 1 ? "pack" : "packs")}";
        UnassignedNote = unassigned.Count == 0 ? null
            : $"Some ingredients have no group: {string.Join("; ", unassigned)}. Give them one on the Groups or Mixes screen before recording.";
    }

    private Task RecordWithConfirmationAsync()
    {
        if (UnassignedNote is { } note)
        {
            return RunSafelyAsync(() => Task.FromException(new BusinessRuleException(note)));
        }

        return RunWithConfirmationAsync($"Record {Summary}? Each pack gets a number and a label.", RecordAsync);
    }

    /// <summary>
    /// Saves the session, its packs made from the groups and assignments as they are at this moment (another PC may have
    /// changed them since the worksheet was shown), then empties the worksheet and opens the printout.
    /// </summary>
    private async Task RecordAsync()
    {
        await ReadGroupsAsync();
        var session = WorksheetRules.SessionFor(
            _worksheet, _resolver, _groups, _clock.GetLocalNow().DateTime, _worksheetSource, _description, _forDate);
        await _packs.RecordAsync(session, CancellationToken.None);

        LastRecorded = session;
        ClearWorksheet();
        var (first, last) = (session.Packs.Min(p => p.Id), session.Packs.Max(p => p.Id));
        SuccessMessage = session.Packs.Count == 1
            ? $"Recorded 1 pack, number #{first}."
            : $"Recorded {session.Packs.Count} packs, numbered #{first} to #{last}.";
        await ShowPrintout.Handle(session);
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();
        foreach (var item in items)
        {
            collection.Add(item);
        }
    }
}
