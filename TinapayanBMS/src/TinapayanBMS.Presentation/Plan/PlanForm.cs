using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Plan;

/// <summary>A line of a plan's form as it stands.</summary>
public sealed record PlanLineSnapshot(
    int ProductId, string ProductName, decimal Units, decimal? MadeUnits, decimal? LeftoverUnits, string? Shift = null, string? LineOrOven = null);

/// <summary>A plan's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record PlanFormSnapshot(
    int EditingId, string Name, DateOnly? MakeOn, bool HalfBatches, ImmutableArray<PlanLineSnapshot> Lines, string PreparedBy, ImmutableArray<int> OrderIds)
    : IFormSnapshot<PlanFormSnapshot>
{
    public bool ShowsSameAs(PlanFormSnapshot other) =>
        (EditingId, Name, MakeOn, HalfBatches, PreparedBy) == (other.EditingId, other.Name, other.MakeOn, other.HalfBatches, other.PreparedBy)
        && Lines.SequenceEqual(other.Lines) && OrderIds.SequenceEqual(other.OrderIds);
}

/// <summary>
/// One tab of the Plan view: a plan (production planning moved here from TinapayanRMS, 2026-10-31): the products to make
/// and how many, half batches or not, and the day; what they sell for and earn; the mixing sheet, the purchase
/// requisition and the notes, worked out again after every change over the copy of RMS's recipes (PlanSheetBuilder), and
/// the products the spare can go to; what was made and left over once it's baked. With its undo, Save (refused over
/// another PC's, its xmin), Save as New and Delete; Weigh this Plan hands the sheet to Prepare, and Print and Export to
/// Excel take it as its tables show it. As the WPF app's Plan screen, in a record view as TinapayanRMS's.
/// </summary>
public sealed partial class PlanForm : RecordScreenState<PlanFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New plan";
    private readonly PlanState _view;
    private readonly ISavedPlanRepository _plans;
    private readonly TimeProvider _clock;
    private PlanSheet _sheet = PlanSheet.Empty;
    private PlanMoney _money = PlanMoney.Empty;

    internal PlanForm(PlanState view, ISavedPlanRepository plans, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _view = view;
        _plans = plans;
        _clock = clock;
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
        SaveCommand = new ScreenCommand(() => RunSaveAsync(() => SaveAsync(asNew: false)), () => History.IsDirty || EditingId == 0);
        SaveAsNewCommand = new ScreenCommand(() => RunSaveAsync(() => SaveAsync(asNew: true)), () => EditingId != 0);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(SelectedRow!, this), () => SelectedRow is not null);
        AddLineCommand = new ScreenCommand(() => RunSafelyAsync(AddLine), () => !IsApproved && ProductToAdd is not null && UnitsToAdd > 0);
        RemoveLineCommand = new ScreenCommand(() => RunSafelyAsync(RemoveLine), () => !IsApproved && SelectedLine is not null);
        UseSpareCommand = new ScreenCommand<SpareUse>(spare => RunSafelyAsync(() => UseSpare(spare)), _ => !IsApproved);
        ClearMakeOnCommand = ScreenCommand.Of(() => AsUndoStep(() => MakeOn = null), () => MakeOn is not null);
        WeighCommand = new ScreenCommand(() => RunSafelyAsync(Weigh), () => HasSheet);
        PrintCommand = new ScreenCommand(() => RunSafelyAsync(() => _view.Print(Printout())), () => Lines.Count > 0);
        ExportCommand = new ScreenCommand(() => ExportToExcelAsync(PlanState.ExportTitle), () => Lines.Count > 0);
        StartSchedule();
        ClearForm();
    }

    /// <summary>The view this form is a tab of.</summary>
    public PlanState View => _view;

    private int _editingId;

    /// <summary>The saved plan the form holds: 0 for a new one.</summary>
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

    public int RecordId => SelectedRow?.Id ?? EditingId;

    public string TabTitle => HeaderTitle;

    private SavedPlan? _selectedRow;

    /// <summary>The saved plan the form is for: <see cref="Pick"/> loads it, a load points it at its fresh copy.</summary>
    public SavedPlan? SelectedRow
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

    private string _headerTitle = NewTitle;

    /// <summary>The saved name of the plan the form shows, or "New plan".</summary>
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

    private string _planName = string.Empty;

    /// <summary>What Save saves the plan as.</summary>
    public string PlanName
    {
        get => _planName;
        set => RaiseAndSetIfChanged(ref _planName, value ?? string.Empty);
    }

    private DateOnly? _makeOn;

    /// <summary>The day the plan is made, saved with it; null for a plan for any day.</summary>
    public DateOnly? MakeOn
    {
        get => _makeOn;
        set => RaiseAndSetIfChanged(ref _makeOn, value);
    }

    private bool _halfBatches;

    /// <summary>Each mix is rounded up to the next half batch rather than a whole one. The plan is worked out again.</summary>
    public bool HalfBatches
    {
        get => _halfBatches;
        set
        {
            if (RaiseAndSetIfChanged(ref _halfBatches, value))
            {
                Replan();
            }
        }
    }

    /// <summary>The products to make, in the table's order.</summary>
    public ObservableCollection<PlanLineRow> Lines { get; } = [];

    private PlanLineRow? _selectedLine;

    public PlanLineRow? SelectedLine
    {
        get => _selectedLine;
        set => RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private RmsProduct? _productToAdd;

    public RmsProduct? ProductToAdd
    {
        get => _productToAdd;
        set => RaiseAndSetIfChanged(ref _productToAdd, value);
    }

    private int _unitsToAdd = 1;

    /// <summary>How many sellable units of the product to add: pieces, or boxes for a box.</summary>
    public int UnitsToAdd
    {
        get => _unitsToAdd;
        set => RaiseAndSetIfChanged(ref _unitsToAdd, value);
    }

    private IReadOnlyList<SheetRow> _sheetRows = [];

    /// <summary>The mixing sheet: each mix by name, then each made ingredient to prepare.</summary>
    public IReadOnlyList<SheetRow> Sheet
    {
        get => _sheetRows;
        private set => RaiseAndSetIfChanged(ref _sheetRows, value);
    }

    /// <summary>The purchase requisition: each purchased material's total, what to buy and what it costs.</summary>
    public IReadOnlyList<RequisitionRow> Requisition => _sheet.Requisition;

    /// <summary>What the plan couldn't work out, in sentences.</summary>
    public IReadOnlyList<string> Notes => _sheet.Notes;

    /// <summary>The products the mixes' spare can go to with no more mixing: the Use the Spare buttons.</summary>
    public IReadOnlyList<SpareUse> SpareUses => _sheet.SpareUses;

    /// <summary>The plan comes to something to weigh.</summary>
    public bool HasSheet => Sheet.Count > 0;

    private string _summary = "Add the products to make, and how many.";

    /// <summary>"4 mixes to make, and 1 made ingredient to prepare", or what to do with an empty plan.</summary>
    public string Summary
    {
        get => _summary;
        private set => RaiseAndSetIfChanged(ref _summary, value);
    }

    private string _moneyText = string.Empty;

    /// <summary>"Sales 12,400.00 · Profit 3,100.00 · Profit margin 28.1%"; blank with no sales.</summary>
    public string MoneyText
    {
        get => _moneyText;
        private set => RaiseAndSetIfChanged(ref _moneyText, value);
    }

    /// <summary>Which products have no Current Price, so are counted at their worked-out selling price; null when all have one.</summary>
    public string? SalesNote => _money.Note;

    private string _requisitionText = string.Empty;

    /// <summary>"Cost 4,210.00 · Buy cost 5,600.00".</summary>
    public string RequisitionText
    {
        get => _requisitionText;
        private set => RaiseAndSetIfChanged(ref _requisitionText, value);
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    /// <summary>Saves the plan as <see cref="PlanName"/>: over the saved plan the form holds, or as a new one.</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Saves the plan as a new plan, leaving the one the form opened as it was saved.</summary>
    public ScreenCommand SaveAsNewCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    /// <summary>Adds the picked product's units to the plan, on a line of its own.</summary>
    public ScreenCommand AddLineCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>A Use the Spare button ("30 Ube Roll"): that many more units of the product, on its first line.</summary>
    public ScreenCommand<SpareUse> UseSpareCommand { get; }

    /// <summary>Takes the plan's day away: a plan for any day.</summary>
    public ScreenCommand ClearMakeOnCommand { get; }

    /// <summary>Puts the mixing sheet on the Prepare screen's worksheet, to weigh.</summary>
    public ScreenCommand WeighCommand { get; }

    /// <summary>The plan on paper: what to make, the mixing sheet, the purchase requisition and the notes.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>The plan, the mixing sheet and the purchase requisition, to an Excel workbook.</summary>
    public ScreenCommand ExportCommand { get; }

    /// <summary>The user picks <paramref name="plan"/> (a list's row, an address): it fills the form, unless it's the one showing.</summary>
    public void Pick(SavedPlan? plan)
    {
        if (plan?.Id != SelectedRow?.Id || plan is null)
        {
            SelectedRow = plan;
            LoadIntoForm(plan);
        }
    }

    /// <summary>What the view says on the form's behalf: today's plan opened by itself.</summary>
    internal void Say(string message) => SuccessMessage = message;

    /// <summary>New: an empty plan in this form.</summary>
    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    /// <summary>
    /// The WPF app's table, as it was left: its saved plan (<paramref name="open"/>) in the form, or a new one, then the
    /// table's lines and choices over it, as changes not yet saved where they differ.
    /// </summary>
    internal void StartFrom(PlanDraft draft, SavedPlan? open)
    {
        SelectedRow = open;
        LoadIntoForm(open);
        ReplaceLines(draft.Lines.Select(l => new PlanLineSnapshot(l.ProductId, l.ProductName, l.Units, l.MadeUnits, l.LeftoverUnits)));
        _halfBatches = draft.HalfBatches;
        RaisePropertyChanged(nameof(HalfBatches));
        MakeOn = draft.MakeOn;
        PlanName = draft.PlanName;
        Replan();
    }

    /// <summary>What the form was showing as the view's load set out, and what it found.</summary>
    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedRow?.Id };

    /// <summary>The view's load, its list merged: the form points at its plan's fresh copy, what's typed left as it is.</summary>
    internal void TakeLoad(Load load)
    {
        SelectedRow = _view.List.Rows.FirstOrDefault(p => p.Id == load.SelectedId);
        if (EditingId != 0 && SelectedRow is { } showing)
        {
            load.SavedSince = FollowSavedVersion(showing.Version);
        }
    }

    /// <summary>
    /// The view's load is merged: a plan saved since, with nothing typed, fills the form again; one deleted on another PC
    /// leaves its products in the form as a new plan; and the plan is worked out again over the copy as it's read now.
    /// </summary>
    internal void EndLoad(Load load)
    {
        if (load.SavedSince && SelectedRow is { } savedAgain)
        {
            LoadIntoForm(savedAgain);
        }
        else if (EditingId != 0 && SelectedRow is null)
        {
            EditingId = 0;
            SavedVersion = null;
            HeaderTitle = NewTitle;
        }

        Replan();
        OpenRecordAskedFor();
    }

    private PlanLineRow LineOf(PlanLineSnapshot line)
    {
        var product = _view.Planning.Products.GetValueOrDefault(line.ProductId);
        var row = new PlanLineRow(line.ProductId, product?.Name ?? line.ProductName, line.Units, product is { IsComposite: false } ? product.QuantityRequired : 0, Replan);
        row.TakeResults(line.MadeUnits, line.LeftoverUnits);
        row.TakeSchedule(line.Shift, line.LineOrOven);
        return row;
    }

    private void ReplaceLines(IEnumerable<PlanLineSnapshot> lines)
    {
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(LineOf(line));
        }

        SelectedLine = null;
    }

    private void AddLine()
    {
        if (ProductToAdd is not { } product || UnitsToAdd <= 0)
        {
            return;
        }

        AsUndoStep(() => Lines.Add(LineOf(new PlanLineSnapshot(product.Id, product.Name, UnitsToAdd, null, null))));
        Replan();
    }

    private void RemoveLine()
    {
        if (SelectedLine is { } line)
        {
            AsUndoStep(() => Lines.Remove(line));
            SelectedLine = null;
            Replan();
        }
    }

    private void UseSpare(SpareUse spare)
    {
        if (Lines.FirstOrDefault(l => l.ProductId == spare.ProductId) is { } line)
        {
            AsUndoStep(() => line.Units += spare.Units);
            SuccessMessage = $"{spare.Text} added to the plan, from what the mixes have spare.";
        }
    }

    private Task Weigh() =>
        HasSheet
            ? _view.Weigh(new PlanToWeigh(_sheet, Description(), MakeOn))
            : throw new BusinessRuleException("There's nothing to weigh: the plan has no mixes yet.");

    /// <summary>The saved plan's label, "Saturday · Sat 7 Nov", while it's as saved; else its products, "Ube Roll × 40, …".</summary>
    private string Description() =>
        SelectedRow is { } plan && !History.IsDirty
            ? plan.MakeOn is { } day ? $"{plan.Name} · {day.ToString("ddd d MMM", CultureInfo.CurrentCulture)}" : plan.Name
            : PlanToWeigh.DescriptionOf(Lines);

    /// <summary>The plan on paper, as the tables show it now.</summary>
    public PlanPrintout Printout() => new(
        EditingId == 0 ? null : PlanName.Trim(),
        MakeOn,
        HalfBatches,
        [.. Lines.Select(l => new PlanPrintLine(l.ProductName, l.Units, l.PiecesText, l.Sales, l.Profit))],
        Sheet,
        _sheet,
        _money,
        _clock.GetLocalNow().DateTime);

    private async Task SaveAsync(bool asNew)
    {
        var plan = new SavedPlan
        {
            Id = asNew ? 0 : EditingId,
            Version = asNew ? 0 : SavedVersionToSend ?? 0,
            Name = PlanName,
            SavedAt = _clock.GetLocalNow().DateTime,
            MakeOn = MakeOn,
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
                    Shift = l.Shift,
                    LineOrOven = l.LineOrOven,
                }),
            ],
            PreparedBy = PreparedBy,
            Orders = [.. Orders.Select(o => new SavedPlanOrder { ProductionOrderId = o.Id })],
        };
        var saved = await _plans.SaveAsync(plan, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        var fresh = _view.List.Rows.FirstOrDefault(p => p.Id == saved.Id) ?? saved;
        SelectedRow = fresh;
        LoadIntoForm(fresh);
        SuccessMessage = $"{fresh.Name} was saved.";
    }

    private void ClearForm()
    {
        History.Clear();
        SelectedRow = null;
        FormVersion++;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        PlanName = string.Empty;
        MakeOn = null;
        _halfBatches = false;
        RaisePropertyChanged(nameof(HalfBatches));
        ReplaceLines([]);
        LoadSchedule(null);
        Replan();
        History.MarkClean();
    }

    /// <summary>The saved plan into the form; nothing picked clears it.</summary>
    private void LoadIntoForm(SavedPlan? plan)
    {
        if (plan is null)
        {
            ClearForm();
            return;
        }

        History.Clear();
        if (plan.Id != EditingId)
        {
            FormVersion++;
        }

        EditingId = plan.Id;
        SavedVersion = plan.Version;
        HeaderTitle = plan.Name;
        PlanName = plan.Name;
        MakeOn = plan.MakeOn;
        _halfBatches = plan.HalfBatches;
        RaisePropertyChanged(nameof(HalfBatches));
        ReplaceLines(plan.Lines.OrderBy(l => l.SortOrder).Select(l => new PlanLineSnapshot(l.ProductId, l.ProductName, l.Units, l.MadeUnits, l.LeftoverUnits, l.Shift, l.LineOrOven)));
        LoadSchedule(plan);
        Replan();
        History.MarkClean();
    }

    /// <summary>Works the mixing sheet, the requisition and the money out from the table over the copy, as RMS's Production Plan did.</summary>
    private void Replan()
    {
        List<(int ProductId, decimal Units)> orders = [.. Lines.Select(l => (l.ProductId, l.Units))];
        _sheet = PlanSheetBuilder.Build([.. orders.Where(o => o.Units > 0m)], _view.Planning, HalfBatches);
        _money = PlanSheetBuilder.MoneyOf(orders, _view.Planning);
        for (var i = 0; i < Lines.Count; i++)
        {
            Lines[i].SalesFigures = _money.Lines[i];
        }

        Sheet = [.. _sheet.Mixes.Select(SheetRow.Of), .. _sheet.Prepared.Select(SheetRow.Of)];
        RaisePropertyChanged(nameof(Requisition));
        RaisePropertyChanged(nameof(Notes));
        RaisePropertyChanged(nameof(SpareUses));
        RaisePropertyChanged(nameof(HasSheet));
        RaisePropertyChanged(nameof(SalesNote));
        MoneyText = _money.Lines.Any(l => l is not null)
            ? string.Create(CultureInfo.CurrentCulture, $"Sales {_money.Sales:#,0.00} · Profit {_money.Profit:#,0.00} · Profit margin {_money.MarginPercent:#,0.0}%")
            : string.Empty;
        RequisitionText = _sheet.Requisition.Count == 0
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

    protected override PlanFormSnapshot CaptureSnapshot() => new(
        EditingId,
        PlanName,
        MakeOn,
        HalfBatches,
        [.. Lines.Select(l => new PlanLineSnapshot(l.ProductId, l.ProductName, l.Units, l.MadeUnits, l.LeftoverUnits, l.Shift, l.LineOrOven))],
        PreparedBy,
        [.. Orders.Select(o => o.Id)]);

    protected override void RestoreSnapshot(PlanFormSnapshot snapshot, PlanFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        PlanName = snapshot.Name;
        MakeOn = snapshot.MakeOn;
        _halfBatches = snapshot.HalfBatches;
        RaisePropertyChanged(nameof(HalfBatches));
        ReplaceLines(snapshot.Lines);
        PreparedBy = snapshot.PreparedBy;
        ReplaceOrders(snapshot.OrderIds);
        Replan();
    }

    protected override string UnsavedChangesName => string.IsNullOrWhiteSpace(PlanName) ? "the new plan" : PlanName.Trim();

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        LoadIntoForm(SelectedRow);
        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, p => p.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedRow?.Id;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.FirstOrDefault(p => p.Id == id) is not { } plan)
        {
            return false;
        }

        Pick(plan);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _sheetRequests.Dispose();
}
