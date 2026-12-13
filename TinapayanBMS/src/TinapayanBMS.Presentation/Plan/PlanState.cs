using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Plan;

/// <summary>
/// The Plan view: the saved plans (<see cref="List"/>) beside a strip of tabs, each a plan's form (<see cref="PlanForm"/>):
/// a saved plan, or a new one, each with its changes and undo. A plan picked opens in the preview tab; New starts one in a
/// tab of its own. Production Results add up every saved plan. The first time it's shown it opens the WPF app's Plan table
/// in a tab, if this PC has one, or else today's saved plan, as RMS's Production Plan opened it by itself; and otherwise a
/// new plan. As TinapayanRMS's record views, the port's Phase 8.
/// </summary>
public sealed class PlanState : RecordViewState<PlanForm>, IPlansListHost, IPrintScreen
{
    public const string ExportTitle = "Production Plan";
    public const string ResultsExportTitle = "Production Results";
    private readonly IRecipeCopyRepository _recipes;
    private readonly ISavedPlanRepository _plans;
    private readonly IKeptPlanTable _keptTable;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Subject<PlanToWeigh> _weighRequests = new();
    private readonly Subject<PlanPrintout> _printRequests = new();
    private readonly Subject<SchedulePrintout> _scheduleRequests = new();
    private Dictionary<int, OrderSummary> _orderSummaries = [];
    private bool _opened;

    public PlanState(
        IRecipeCopyRepository recipes, ISavedPlanRepository plans, IKeptPlanTable keptTable, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _plans = plans;
        _keptTable = keptTable;
        _staff = staff;
        _clock = clock;
        _logger = logger;
        List = new PlansList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));
        ExportResultsCommand = new ScreenCommand(() => ExportToExcelAsync(ResultsExportTitle), () => Results.Count > 0);
        PrintCommand = new ScreenCommand(() => Form?.PrintCommand.ExecuteAsync() ?? Task.CompletedTask, () => Form?.PrintCommand.CanExecute() == true);
    }

    /// <summary>The saved plans, the newest saved first.</summary>
    public PlansList List { get; }

    public override ScreenCommand LoadCommand { get; }

    /// <summary>New, from the list, a form or the Vim keys' <c>:new</c>: a new plan in a tab of its own.</summary>
    public override ScreenCommand NewCommand { get; }

    /// <summary>Production Results to an Excel workbook, as the table shows them.</summary>
    public ScreenCommand ExportResultsCommand { get; }

    /// <summary>IPrintScreen, for the Vim keys' <c>:print</c>: the plan in the tab showing, as its Print does.</summary>
    public ScreenCommand PrintCommand { get; }

    private IReadOnlyList<RmsProduct> _products = [];

    /// <summary>The products in the copy of RMS, by name: what a form's picker offers.</summary>
    public IReadOnlyList<RmsProduct> Products
    {
        get => _products;
        private set => RaiseAndSetIfChanged(ref _products, value);
    }

    /// <summary>The copy of RMS's recipes as planning reads it, as the last load found it.</summary>
    public PlanningData Planning { get; private set; } = PlanningData.Empty;

    private IReadOnlyList<ProductionResultRow> _results = [];

    /// <summary>Production Results: every saved plan with what was made typed in, by product category.</summary>
    public IReadOnlyList<ProductionResultRow> Results
    {
        get => _results;
        private set => RaiseAndSetIfChanged(ref _results, value);
    }

    /// <summary>A plan to weigh: ScreenLinks puts it on the Prepare screen's worksheet and shows it.</summary>
    public IObservable<PlanToWeigh> WeighRequests => _weighRequests;

    /// <summary>A plan to print: ScreenLinks opens the Print dialog on it.</summary>
    public IObservable<PlanPrintout> PrintRequests => _printRequests;

    internal Task Weigh(PlanToWeigh plan)
    {
        _weighRequests.OnNext(plan);
        return Task.CompletedTask;
    }

    internal void Print(PlanPrintout printout) => _printRequests.OnNext(printout);

    private IReadOnlyList<string> _planners = [];

    /// <summary>Who can prepare a schedule: the active Production Planners in Settings → Staff.</summary>
    public IReadOnlyList<string> Planners
    {
        get => _planners;
        private set => RaiseAndSetIfChanged(ref _planners, value);
    }

    private IReadOnlyList<string> _supervisors = [];

    /// <summary>Who can approve a schedule: the active Production Supervisors.</summary>
    public IReadOnlyList<string> Supervisors
    {
        get => _supervisors;
        private set => RaiseAndSetIfChanged(ref _supervisors, value);
    }

    /// <summary>When the copy of RMS's recipes was made: the recipes a schedule's batches are worked out from.</summary>
    public DateTime? RecipesAsOf { get; private set; }

    /// <summary>Asked to print a Production Schedule: the window's links show it in the Print dialog.</summary>
    public IObservable<SchedulePrintout> ScheduleRequests => _scheduleRequests;

    internal Task PrintSchedule(SchedulePrintout printout)
    {
        _scheduleRequests.OnNext(printout);
        return Task.CompletedTask;
    }

    /// <summary>The accepted orders needed on <paramref name="day"/> that no other plan is made from.</summary>
    internal async Task<IReadOnlyList<ProductionOrder>> OrdersForScheduleAsync(DateOnly day, int planId)
    {
        var orders = await _plans.GetOrdersToScheduleAsync(day, planId, CancellationToken.None);

        // Not on a plan yet, so not among those the load read: the plan's Orders table shows them from these.
        foreach (var o in orders)
        {
            _orderSummaries[o.Id] = new OrderSummary(
                o.Id, o.Kind, o.Store?.Name ?? string.Empty, o.OrderNumber, o.CustomerName, o.NeededOn, o.NeededAt, o.Status,
                o.Lines.Sum(l => l.Quantity), string.Join(", ", o.Lines.Select(l => l.ProductName).Distinct()), [.. o.Lines.Select(l => l.ProductId).Distinct()], o.Version);
        }

        return orders;
    }

    /// <summary>An order a plan is made from, as the last load read it; one gone since shows by its number alone.</summary>
    internal PlanOrderRow OrderRow(int id) => _orderSummaries.GetValueOrDefault(id) is { } o
        ? new PlanOrderRow(o.Id, o.OrderNumber, o.StoreName, o.CustomerName, Orders.OrderText.NeededText(o.NeededOn, o.NeededAt), o.NeededAt, o.Units, o.Products, o.ProductIds)
        : new PlanOrderRow(id, $"#{id}", string.Empty, null, string.Empty, null, 0m, string.Empty, []);

    protected override RecordList ViewList => List;

    protected override PlanForm NewForm() => new(this, _plans, _clock, _logger);

    private async Task LoadAsync()
    {
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var planning = await _recipes.GetPlanningDataAsync(CancellationToken.None);
        var plans = await _plans.GetAllAsync(CancellationToken.None);
        var orders = await _plans.GetScheduledOrdersAsync(CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        RecipesAsOf = (await _recipes.GetLastSyncAsync(CancellationToken.None))?.SyncedAt;
        _orderSummaries = orders.ToDictionary(o => o.Id);
        Planning = planning;
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Products = [.. products.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
                Planners = StaffRules.Holding(staff, StaffRoles.ProductionPlanner);
                Supervisors = StaffRules.Holding(staff, StaffRoles.ProductionSupervisor);
                List.TakeRows(plans);
                Results = ProductionResults.Analyse(plans, planning.Products);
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

        if (!_opened)
        {
            _opened = true;
            OpenFirst(plans);
        }

        OpenRecordWaiting();
    }

    /// <summary>
    /// The first load: the WPF app's table in a tab, its saved plan with it, if this PC kept one; or, with no plan asked for
    /// by an address, today's saved plan; or a new plan.
    /// </summary>
    private void OpenFirst(IReadOnlyList<SavedPlan> plans)
    {
        if (_keptTable.Take() is { } table)
        {
            var open = table.OpenPlanId is { } id ? plans.FirstOrDefault(p => p.Id == id) : null;
            OpenInTab(open?.Id ?? 0, keep: true, form => form.StartFrom(table, open));
            return;
        }

        if (RecordToOpen is not null || Tabs.All.Count > 0)
        {
            return;
        }

        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        if (plans.FirstOrDefault(p => p.MakeOn == today) is { } todays)
        {
            OpenFromList(todays);
            Form!.Say($"{todays.Name}, the plan for today, is open.");
            return;
        }

        OpenDraft(form => form.StartNew());
    }

    private void OpenFromList(SavedPlan plan, bool keep = false) => OpenInTab(plan.Id, keep, form => form.Pick(plan));

    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(p => p.Id == id) is not { } plan)
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(plan);
    }

    /// <summary>The Vim command line's <c>:e name</c>: opens the saved plan the name means best.</summary>
    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, p => p.Name, text) is not { } plan)
        {
            return false;
        }

        OpenRecord(plan.Id);
        return true;
    }

    /// <summary>Deletes <paramref name="plan"/> once it's confirmed; its tab closes.</summary>
    internal Task DeleteAsync(SavedPlan plan, PlanForm? asker) =>
        DeleteRecordAsync(
            plan.Id,
            asker,
            $"Delete the saved plan {plan.Name}?",
            () => _plans.DeleteAsync(plan.Id, asker?.SelectedRow?.Id == plan.Id ? asker.SelectedRow.Version : plan.Version, CancellationToken.None));

    SavedPlan? IPlansListHost.SelectedRow => Form?.SelectedRow;

    void IPlansListHost.Pick(SavedPlan plan) => OpenFromList(plan);

    void IPlansListHost.KeepOpen(SavedPlan plan) => OpenFromList(plan, keep: true);

    void IPlansListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IPlansListHost.DeleteAsync(SavedPlan plan) => DeleteAsync(plan, Form);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _weighRequests.Dispose();
            _printRequests.Dispose();
            _scheduleRequests.Dispose();
        }

        base.Dispose(disposing);
    }
}
