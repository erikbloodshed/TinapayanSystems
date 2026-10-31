using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Linq;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.UI.Printing;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The Plan screen (2026-10-31, when production planning moved here from TinapayanRMS, its Production Plan retired): the
/// products to make and how many, half batches or not, and the day; what they sell for and earn; the mixing sheet, the
/// purchase requisition and the notes, worked out from them over the copy of RMS's recipes (PlanSheetBuilder), and the
/// products the spare can go to; what was made and left over once it's baked, and Production Results over every saved
/// plan; the plans saved under a name; print and export; and Weigh this plan, which hands the sheet to the Prepare screen.
/// The sheet is worked out again after every edit, and the table is kept for this Windows user (ISettingsStore), so a
/// restart opens on it; an empty table opens today's saved plan by itself, as RMS's did.
/// </summary>
public sealed class PlanViewModel : ViewModelBase, IRecordScreen, IPrintScreen, IOpenByName
{
    public const string ExportTitle = "Production Plan";

    public const string ResultsExportTitle = "Production Results";

    private readonly IRecipeCopyRepository _recipes;
    private readonly ISavedPlanRepository _savedPlans;
    private readonly ISettingsStore _settings;
    private readonly TimeProvider _clock;

    private PlanningData _planning = PlanningData.Empty;
    private PlanSheet _sheet = PlanSheet.Empty;
    private PlanMoney _money = PlanMoney.Empty;

    // Set while a plan is put into the table whole (opened, kept, or cleared), which isn't an edit of it.
    private bool _applying;

    // The first load puts the kept table back, or opens today's plan for an empty one; later loads leave the table be.
    private bool _restored;

    public PlanViewModel(IRecipeCopyRepository recipes, ISavedPlanRepository savedPlans, ISettingsStore settings, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _savedPlans = savedPlans;
        _settings = settings;
        _clock = clock;

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(LoadAsync));
        AddLineCommand = ReactiveCommand.Create(
            AddLine, this.WhenAnyValue(vm => vm.ProductToAdd, vm => vm.UnitsToAdd, (product, units) => product is not null && units > 0));
        RemoveLineCommand = ReactiveCommand.Create(RemoveLine, this.WhenAnyValue(vm => vm.SelectedLine).Select(line => line is not null));
        ClearCommand = ReactiveCommand.CreateFromTask(ClearWithConfirmationAsync);
        ClearMakeOnCommand = ReactiveCommand.Create(() => { MakeOn = null; });
        UseSpareCommand = ReactiveCommand.Create<SpareUse>(UseSpare);

        var hasOpenPlan = this.WhenAnyValue(vm => vm.OpenPlan).Select(plan => plan is not null);
        OpenPlanCommand = ReactiveCommand.CreateFromTask(OpenWithConfirmationAsync, this.WhenAnyValue(vm => vm.SelectedPlan).Select(plan => plan is not null));
        SavePlanCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => SaveAsync(asNew: false)));
        SaveAsNewCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => SaveAsync(asNew: true)), hasOpenPlan);
        DeletePlanCommand = ReactiveCommand.CreateFromTask(DeleteWithConfirmationAsync, hasOpenPlan);
        WeighCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(WeighAsync), this.WhenAnyValue(vm => vm.HasSheet));
        PrintCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(async () => await ShowPrintout.Handle(Printout())), this.WhenAnyValue(vm => vm.HasLines));
        ExportCommand = ReactiveCommand.CreateFromTask(() => ExportToExcelAsync(ExportTitle), this.WhenAnyValue(vm => vm.HasLines));
        ExportResultsCommand = ReactiveCommand.CreateFromTask(() => ExportToExcelAsync(ResultsExportTitle));

        this.WhenAnyValue(vm => vm.HalfBatches).Skip(1).Subscribe(_ => Edited());
        this.WhenAnyValue(vm => vm.MakeOn).Skip(1).Subscribe(_ => MarkChanged());
        this.WhenAnyValue(vm => vm.PlanName).Skip(1).Subscribe(_ => Keep());
    }

    /// <summary>The products in the copy of RMS, by name: what the picker offers.</summary>
    public ObservableCollection<RmsProduct> Products { get; } = [];

    private RmsProduct? _productToAdd;
    public RmsProduct? ProductToAdd
    {
        get => _productToAdd;
        set => this.RaiseAndSetIfChanged(ref _productToAdd, value);
    }

    private long _unitsToAdd = 1;
    /// <summary>How many sellable units of the product to add: pieces, or boxes for a box.</summary>
    public long UnitsToAdd
    {
        get => _unitsToAdd;
        set => this.RaiseAndSetIfChanged(ref _unitsToAdd, value);
    }

    /// <summary>The products to make, in the table's order.</summary>
    public ObservableCollection<PlanLineRow> Lines { get; } = [];

    private bool _hasLines;
    public bool HasLines
    {
        get => _hasLines;
        private set => this.RaiseAndSetIfChanged(ref _hasLines, value);
    }

    private PlanLineRow? _selectedLine;
    public PlanLineRow? SelectedLine
    {
        get => _selectedLine;
        set => this.RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private bool _halfBatches;
    /// <summary>Each mix is rounded up to the next half batch rather than a whole one, for a kitchen that can mix half a batch.</summary>
    public bool HalfBatches
    {
        get => _halfBatches;
        set => this.RaiseAndSetIfChanged(ref _halfBatches, value);
    }

    private DateTime? _makeOn;
    /// <summary>The day the plan is made, saved with it; null for a plan for any day.</summary>
    public DateTime? MakeOn
    {
        get => _makeOn;
        set => this.RaiseAndSetIfChanged(ref _makeOn, value);
    }

    /// <summary>The mixing sheet: each mix by name, then each made ingredient to prepare.</summary>
    public ObservableCollection<SheetRow> Sheet { get; } = [];

    /// <summary>The purchase requisition: each purchased material's total, ingredients first, what to buy and what it costs.</summary>
    public ObservableCollection<RequisitionRow> Requisition { get; } = [];

    /// <summary>Production Results: every saved plan with what was made typed in, by product category.</summary>
    public ObservableCollection<ProductionResultRow> Results { get; } = [];

    private bool _hasSheet;
    /// <summary>The plan comes to something to weigh.</summary>
    public bool HasSheet
    {
        get => _hasSheet;
        private set => this.RaiseAndSetIfChanged(ref _hasSheet, value);
    }

    private string _summary = "Add the products to make, and how many.";
    /// <summary>"4 mixes to make, and 1 made ingredient to prepare", or what to do with an empty plan.</summary>
    public string Summary
    {
        get => _summary;
        private set => this.RaiseAndSetIfChanged(ref _summary, value);
    }

    private string _moneyText = string.Empty;
    /// <summary>"Sales 12,400.00 · Profit 3,100.00 · Profit margin 28.1%": the plan's lines added up; blank with no sales.</summary>
    public string MoneyText
    {
        get => _moneyText;
        private set => this.RaiseAndSetIfChanged(ref _moneyText, value);
    }

    private string? _salesNote;
    /// <summary>Which products have no Current Price, so are counted at their worked-out selling price; null when all have one.</summary>
    public string? SalesNote
    {
        get => _salesNote;
        private set => this.RaiseAndSetIfChanged(ref _salesNote, value);
    }

    private string _requisitionText = string.Empty;
    /// <summary>"Cost 4,210.00 · Buy cost 5,600.00": what's needed costs, and what the whole units to buy cost.</summary>
    public string RequisitionText
    {
        get => _requisitionText;
        private set => this.RaiseAndSetIfChanged(ref _requisitionText, value);
    }

    private IReadOnlyList<string> _notes = [];
    /// <summary>What the plan couldn't work out, in sentences: a section with no piece size, a made ingredient with no BOM.</summary>
    public IReadOnlyList<string> Notes
    {
        get => _notes;
        private set => this.RaiseAndSetIfChanged(ref _notes, value);
    }

    private IReadOnlyList<SpareUse> _spareUses = [];
    /// <summary>The products the mixes' spare can go to with no more mixing: the Use the spare buttons.</summary>
    public IReadOnlyList<SpareUse> SpareUses
    {
        get => _spareUses;
        private set
        {
            this.RaiseAndSetIfChanged(ref _spareUses, value);
            this.RaisePropertyChanged(nameof(HasSpareUses));
        }
    }

    public bool HasSpareUses => SpareUses.Count > 0;

    /// <summary>The saved plans, newest first.</summary>
    public ObservableCollection<PlanOption> Plans { get; } = [];

    private PlanOption? _selectedPlan;
    public PlanOption? SelectedPlan
    {
        get => _selectedPlan;
        set => this.RaiseAndSetIfChanged(ref _selectedPlan, value);
    }

    private SavedPlan? _openPlan;
    /// <summary>The saved plan open in the table, as it was opened or last saved; null when the table's plan isn't saved.</summary>
    public SavedPlan? OpenPlan
    {
        get => _openPlan;
        private set
        {
            this.RaiseAndSetIfChanged(ref _openPlan, value);
            this.RaisePropertyChanged(nameof(Title));
        }
    }

    private string _planName = string.Empty;
    /// <summary>What Save saves the plan as: the open plan's name to start with.</summary>
    public string PlanName
    {
        get => _planName;
        set => this.RaiseAndSetIfChanged(ref _planName, value);
    }

    private bool _hasChanges;
    /// <summary>The table was changed since the open plan was opened or saved, or holds a plan that isn't saved.</summary>
    public bool HasChanges
    {
        get => _hasChanges;
        private set
        {
            this.RaiseAndSetIfChanged(ref _hasChanges, value);
            this.RaisePropertyChanged(nameof(Title));
        }
    }

    /// <summary>"Saturday", "Saturday (changed)", or "New plan".</summary>
    public string Title => OpenPlan is { } plan ? (HasChanges ? $"{plan.Name} (changed)" : plan.Name) : "New plan";

    /// <summary>Input: the plan to weigh. The main window gives it to the Prepare screen and shows it.</summary>
    public Interaction<PlanToWeigh, RxVoid> WeighRequested { get; } = new();

    /// <summary>Input: the plan on paper. The View opens it in the print window.</summary>
    public Interaction<PlanPrintout, RxVoid> ShowPrintout { get; } = new();

    /// <summary>Reads the products, their recipes and the saved plans, and works the plan out again over them.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Adds the picked product's units to the plan, on a line of its own.</summary>
    public ReactiveCommand<RxVoid, RxVoid> AddLineCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> RemoveLineCommand { get; }

    /// <summary>Empties the table and closes the open saved plan, asking first when it has changes not saved.</summary>
    public ReactiveCommand<RxVoid, RxVoid> ClearCommand { get; }

    /// <summary>Takes the plan's day away: a plan for any day.</summary>
    public ReactiveCommand<RxVoid, RxVoid> ClearMakeOnCommand { get; }

    /// <summary>A Use the spare button ("30 Ube Roll"): that many more units of the product in the plan, on its first line.</summary>
    public ReactiveCommand<SpareUse, RxVoid> UseSpareCommand { get; }

    /// <summary>Opens the picked saved plan: its products replace the table's, after asking when those have changes not saved.</summary>
    public ReactiveCommand<RxVoid, RxVoid> OpenPlanCommand { get; }

    /// <summary>Saves the table's plan as <see cref="PlanName"/>: over the open plan, or as a new one when none is open.</summary>
    public ReactiveCommand<RxVoid, RxVoid> SavePlanCommand { get; }

    /// <summary>Saves the table's plan as a new plan called <see cref="PlanName"/>, leaving the open one as it was saved.</summary>
    public ReactiveCommand<RxVoid, RxVoid> SaveAsNewCommand { get; }

    /// <summary>Deletes the open saved plan, after asking. Its products stay in the table.</summary>
    public ReactiveCommand<RxVoid, RxVoid> DeletePlanCommand { get; }

    /// <summary>Puts the mixing sheet on the Prepare screen's worksheet, to weigh.</summary>
    public ReactiveCommand<RxVoid, RxVoid> WeighCommand { get; }

    /// <summary>The plan on paper: what to make, the mixing sheet, the purchase requisition and the notes.</summary>
    public ReactiveCommand<RxVoid, RxVoid> PrintCommand { get; }

    /// <summary>The plan, the mixing sheet and the purchase requisition as the tables show them, to an Excel workbook.</summary>
    public ReactiveCommand<RxVoid, RxVoid> ExportCommand { get; }

    /// <summary>Production Results as the table shows it, to an Excel workbook.</summary>
    public ReactiveCommand<RxVoid, RxVoid> ExportResultsCommand { get; }

    // The Vim command line: :new clears the table, :w saves, :delete deletes the open plan, each as its button does.
    ReactiveCommand<RxVoid, RxVoid> IRecordScreen.NewCommand => ClearCommand;

    ReactiveCommand<RxVoid, RxVoid> IRecordScreen.SaveCommand => SavePlanCommand;

    ReactiveCommand<RxVoid, RxVoid> IRecordScreen.DeleteCommand => DeletePlanCommand;

    /// <summary>
    /// The Vim command line's <c>:e name</c>: picks the saved plan the name means best and opens it, as Open does, asking
    /// first when the table has changes not saved.
    /// </summary>
    public bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(Plans, option => option.Plan.Name, text) is not { } option)
        {
            return false;
        }

        SelectedPlan = option;
        OpenPlanCommand.Execute().Subscribe(_ => { }, _ => { });
        return true;
    }

    private async Task LoadAsync()
    {
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        _planning = await _recipes.GetPlanningDataAsync(CancellationToken.None);
        var plans = await _savedPlans.GetAllAsync(CancellationToken.None);

        ApplyRefresh(() =>
        {
            var (product, picked) = (ProductToAdd?.Id, SelectedPlan?.Plan.Id);
            Replace(Products, products.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase));
            ProductToAdd = Products.FirstOrDefault(p => p.Id == product);
            ShowPlans(plans, picked);
        });

        if (!_restored)
        {
            _restored = true;
            Restore(plans);
        }
        else if (OpenPlan is { } open && plans.All(p => p.Id != open.Id))
        {
            // One deleted on another PC since is no longer open; its products stay in the table.
            OpenPlan = null;
            HasChanges = Lines.Count > 0;
        }
        else if (OpenPlan is { } kept && !HasChanges && plans.First(p => p.Id == kept.Id).Version != kept.Version)
        {
            // Saved on another PC since, with nothing changed here: the table takes its fresh copy.
            PutInTable(plans.First(p => p.Id == kept.Id));
        }

        Replan();
    }

    /// <summary>
    /// The first load: the table as it was left, its open plan pointed at its fresh copy (or closed if it's gone); or, with
    /// nothing kept, the saved plan made today, as RMS's Production Plan opened it by itself.
    /// </summary>
    private void Restore(IReadOnlyList<SavedPlan> plans)
    {
        if (_settings.LoadPlanDraft() is { } draft)
        {
            _applying = true;
            try
            {
                Lines.Clear();
                foreach (var line in draft.Lines)
                {
                    Lines.Add(LineOf(line.ProductId, line.ProductName, line.Units, line.MadeUnits, line.LeftoverUnits));
                }

                HalfBatches = draft.HalfBatches;
                MakeOn = draft.MakeOn?.ToDateTime(TimeOnly.MinValue);
                PlanName = draft.PlanName;
                OpenPlan = draft.OpenPlanId is { } id ? plans.FirstOrDefault(p => p.Id == id) : null;
                HasChanges = draft.HasChanges || (draft.OpenPlanId is not null && OpenPlan is null && Lines.Count > 0);
                HasLines = Lines.Count > 0;
            }
            finally
            {
                _applying = false;
            }

            if (Lines.Count > 0 || OpenPlan is not null)
            {
                return;
            }
        }

        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        if (plans.FirstOrDefault(p => p.MakeOn == today) is { } todays)
        {
            PutInTable(todays);
            SelectedPlan = Plans.FirstOrDefault(p => p.Plan.Id == todays.Id);
            SuccessMessage = $"{todays.Name}, the plan for today, is open.";
        }
    }

    private void ShowPlans(IReadOnlyList<SavedPlan> plans, int? selectId)
    {
        Replace(Plans, plans.Select(p => new PlanOption(p)));
        SelectedPlan = Plans.FirstOrDefault(p => p.Plan.Id == selectId);
        Replace(Results, ProductionResults.Analyse(plans, _planning.Products));
    }

    private PlanLineRow LineOf(int productId, string name, decimal units, decimal? made = null, decimal? left = null)
    {
        var product = _planning.Products.GetValueOrDefault(productId);
        var line = new PlanLineRow(productId, product?.Name ?? name, units, product is { IsComposite: false } ? product.QuantityRequired : 0, Edited);
        var applying = _applying;
        _applying = true;
        line.MadeUnits = made;
        line.LeftoverUnits = left;
        _applying = applying;
        return line;
    }

    private void AddLine()
    {
        if (ProductToAdd is not { } product || UnitsToAdd <= 0)
        {
            return;
        }

        Lines.Add(LineOf(product.Id, product.Name, UnitsToAdd));
        Edited();
    }

    private void RemoveLine()
    {
        if (SelectedLine is { } line)
        {
            Lines.Remove(line);
            Edited();
        }
    }

    private void UseSpare(SpareUse spare)
    {
        ErrorMessage = null;
        if (Lines.FirstOrDefault(l => l.ProductId == spare.ProductId) is { } line)
        {
            line.Units += spare.Units;
            SuccessMessage = $"{spare.Text} added to the plan, from what the mixes have spare.";
        }
    }

    private Task ClearWithConfirmationAsync() => ConfirmUnsavedAsync("Clear the plan? Its changes since it was last saved are lost.", () =>
    {
        PutInTable(null);
        return Task.CompletedTask;
    });

    private Task OpenWithConfirmationAsync() =>
        SelectedPlan is { } option
            ? ConfirmUnsavedAsync($"Open {option.Plan.Name}? The plan in the table has changes that aren't saved, and they're lost.", () =>
            {
                PutInTable(option.Plan);
                SuccessMessage = $"{option.Plan.Name} is open.";
                return Task.CompletedTask;
            })
            : Task.CompletedTask;

    /// <summary>Runs <paramref name="action"/>, asking first when the table holds changes not saved.</summary>
    private Task ConfirmUnsavedAsync(string question, Func<Task> action) =>
        HasChanges && Lines.Count > 0 ? RunWithConfirmationAsync(question, action) : RunSafelyAsync(action);

    /// <summary>Makes the table <paramref name="plan"/>, as saved, or empties it for a new plan.</summary>
    private void PutInTable(SavedPlan? plan)
    {
        _applying = true;
        try
        {
            Lines.Clear();
            foreach (var line in plan?.Lines ?? [])
            {
                Lines.Add(LineOf(line.ProductId, line.ProductName, line.Units, line.MadeUnits, line.LeftoverUnits));
            }

            HalfBatches = plan?.HalfBatches ?? false;
            MakeOn = plan?.MakeOn?.ToDateTime(TimeOnly.MinValue);
            PlanName = plan?.Name ?? string.Empty;
            OpenPlan = plan;
            HasChanges = false;
        }
        finally
        {
            _applying = false;
        }

        Replan();
        Keep();
    }

    private async Task SaveAsync(bool asNew)
    {
        var plan = new SavedPlan
        {
            Id = asNew ? 0 : OpenPlan?.Id ?? 0,
            Version = asNew ? 0 : OpenPlan?.Version ?? 0,
            Name = PlanName,
            SavedAt = _clock.GetLocalNow().DateTime,
            MakeOn = MakeOn is { } day ? DateOnly.FromDateTime(day) : null,
            HalfBatches = HalfBatches,
            Lines =
            [
                .. Lines.Select(l => new SavedPlanLine
                {
                    ProductId = l.ProductId,
                    ProductName = l.ProductName,
                    Units = l.Units,
                    MadeUnits = l.MadeUnits,
                    LeftoverUnits = l.LeftoverUnits,
                }),
            ],
        };

        var saved = await _savedPlans.SaveAsync(plan, CancellationToken.None);
        OpenPlan = saved;
        PlanName = saved.Name;
        HasChanges = false;
        ShowPlans(await _savedPlans.GetAllAsync(CancellationToken.None), saved.Id);
        Keep();
        SuccessMessage = $"{saved.Name} was saved.";
    }

    private Task DeleteWithConfirmationAsync() =>
        OpenPlan is { } plan
            ? RunWithConfirmationAsync($"Delete the saved plan {plan.Name}? Its products stay in the table.", async () =>
            {
                await _savedPlans.DeleteAsync(plan.Id, plan.Version, CancellationToken.None);
                OpenPlan = null;
                HasChanges = Lines.Count > 0;
                ShowPlans(await _savedPlans.GetAllAsync(CancellationToken.None), null);
                Keep();
                SuccessMessage = $"{plan.Name} was deleted.";
            })
            : Task.CompletedTask;

    private async Task WeighAsync()
    {
        if (!HasSheet)
        {
            throw new BusinessRuleException("There's nothing to weigh: the plan has no mixes yet.");
        }

        await WeighRequested.Handle(new PlanToWeigh(_sheet, Description(), MakeOnDate()));
    }

    /// <summary>The saved plan's label, "Saturday · Sat 7 Nov", while it's as saved; else its products, "Ube Roll × 40, …".</summary>
    private string Description() => OpenPlan is { } plan && !HasChanges ? new PlanOption(plan).Label : PlanToWeigh.DescriptionOf(Lines);

    private DateOnly? MakeOnDate() => MakeOn is { } day ? DateOnly.FromDateTime(day) : null;

    /// <summary>The plan on paper, as the tables show it now.</summary>
    public PlanPrintout Printout() => new(
        OpenPlan is null ? null : PlanName,
        MakeOnDate(),
        HalfBatches,
        [.. Lines.Select(l => new PlanPrintLine(l.ProductName, l.Units, l.PiecesText, l.Sales, l.Profit))],
        [.. Sheet],
        _sheet,
        _money,
        _clock.GetLocalNow().DateTime);

    /// <summary>An edit of the plan: worked out again, and its changes to be saved.</summary>
    private void Edited()
    {
        MarkChanged();
        Replan();
    }

    private void MarkChanged()
    {
        if (!_applying)
        {
            HasChanges = true;
            Keep();
        }
    }

    /// <summary>Keeps the table for this Windows user, so a restart opens on it as it is (ISettingsStore.SavePlanDraft).</summary>
    private void Keep()
    {
        if (_applying || !_restored)
        {
            return;
        }

        _settings.SavePlanDraft(new PlanDraft(
            [.. Lines.Select(l => new PlanDraftLine(l.ProductId, l.ProductName, l.Units, l.MadeUnits, l.LeftoverUnits))],
            HalfBatches,
            MakeOnDate(),
            OpenPlan?.Id,
            PlanName,
            HasChanges));
    }

    /// <summary>Works the mixing sheet, the requisition and the money out from the table over the copy, as RMS's Production Plan did.</summary>
    private void Replan()
    {
        if (_applying)
        {
            return;
        }

        HasLines = Lines.Count > 0;
        List<(int ProductId, decimal Units)> orders = [.. Lines.Select(l => (l.ProductId, l.Units))];
        _sheet = PlanSheetBuilder.Build([.. orders.Where(o => o.Units > 0m)], _planning, HalfBatches);
        _money = PlanSheetBuilder.MoneyOf(orders, _planning);
        for (var i = 0; i < Lines.Count; i++)
        {
            Lines[i].SalesFigures = _money.Lines[i];
        }

        Replace(Sheet, [.. _sheet.Mixes.Select(SheetRow.Of), .. _sheet.Prepared.Select(SheetRow.Of)]);
        Replace(Requisition, _sheet.Requisition);
        Notes = _sheet.Notes;
        SpareUses = _sheet.SpareUses;
        HasSheet = Sheet.Count > 0;
        MoneyText = _money.Lines.Any(l => l is not null)
            ? string.Create(CultureInfo.CurrentCulture, $"Sales {_money.Sales:#,0.00} · Profit {_money.Profit:#,0.00} · Profit margin {_money.MarginPercent:#,0.0}%")
            : string.Empty;
        SalesNote = _money.Note;
        RequisitionText = Requisition.Count == 0
            ? string.Empty
            : string.Create(CultureInfo.CurrentCulture, $"Cost {_sheet.TotalCost:#,0.00} · Buy cost {_sheet.TotalBuyCost:#,0.00}");
        Summary = Lines.Count == 0
            ? "Add the products to make, and how many."
            : (_sheet.Mixes.Count, _sheet.Prepared.Count) switch
            {
                (0, 0) => "Nothing to mix: see the notes below.",
                (var mixes, 0) => string.Create(CultureInfo.CurrentCulture, $"{mixes} {(mixes == 1 ? "mix" : "mixes")} to make"),
                (var mixes, var made) => string.Create(
                    CultureInfo.CurrentCulture, $"{mixes} {(mixes == 1 ? "mix" : "mixes")} to make, and {made} made {(made == 1 ? "ingredient" : "ingredients")} to prepare"),
            };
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
