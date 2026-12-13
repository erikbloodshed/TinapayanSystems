using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Orders;

namespace TinapayanBMS.Presentation.Plan;

/// <summary>
/// A plan made from orders: the Production Schedule of SOP-PRD-001 (steps 5, 9 and 10). Take the Orders combines a day's
/// accepted orders into the plan's lines, whole batches only; the plan keeps the orders it covers, gets its number as it's
/// first saved, and once the Production Supervisor approves it (someone other than who prepared it), what it makes is fixed
/// until it's revised. Its printout is the schedule the floor works to.
/// </summary>
public sealed partial class PlanForm
{
    /// <summary>The orders the plan is made from: a Production Schedule's.</summary>
    public ObservableCollection<PlanOrderRow> Orders { get; } = [];

    private string? _scheduleNumber;

    /// <summary>PS-YYYY-####, once it's saved with orders.</summary>
    public string? ScheduleNumber
    {
        get => _scheduleNumber;
        private set => RaiseAndSetIfChanged(ref _scheduleNumber, value);
    }

    private int _revision;

    public int Revision
    {
        get => _revision;
        private set => RaiseAndSetIfChanged(ref _revision, value);
    }

    private string _preparedBy = string.Empty;

    /// <summary>Who drafted the schedule: the Production Planner.</summary>
    public string PreparedBy
    {
        get => _preparedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _preparedBy, value ?? string.Empty))
            {
                RaisePropertyChanged(nameof(Approvers));
            }
        }
    }

    private string? _approvedBy;

    public string? ApprovedBy
    {
        get => _approvedBy;
        private set => RaiseAndSetIfChanged(ref _approvedBy, value);
    }

    private DateTime? _approvedAt;

    public DateTime? ApprovedAt
    {
        get => _approvedAt;
        private set
        {
            if (RaiseAndSetIfChanged(ref _approvedAt, value))
            {
                RaisePropertyChanged(nameof(IsApproved));
            }
        }
    }

    /// <summary>Approved: what it makes is fixed until it's revised.</summary>
    public bool IsApproved => ApprovedAt is not null;

    /// <summary>A plan made from orders: a Production Schedule.</summary>
    public bool IsSchedule => Orders.Count > 0 || ScheduleNumber is not null;

    /// <summary>"PS-2026-0001 · Revision 1 · Approved by Ben Cruz, Mon 30 Nov 2026, 10:00 AM", or a draft's.</summary>
    public string ScheduleText =>
        (ScheduleNumber ?? "Not saved yet")
        + (Revision > 0 ? $" · Revision {Revision}" : string.Empty)
        + (ApprovedAt is { } at
            ? $" · Approved by {ApprovedBy}, {OrderText.NeededText(DateOnly.FromDateTime(at), TimeOnly.FromDateTime(at))}"
            : " · Draft: approved by the Production Supervisor before anything is transferred or weighed");

    private DateOnly _ordersDay;

    /// <summary>The day Take the Orders takes the accepted orders of.</summary>
    public DateOnly OrdersDay
    {
        get => _ordersDay;
        set => RaiseAndSetIfChanged(ref _ordersDay, value);
    }

    /// <summary>Take the Orders: the day's accepted orders on no other plan, combined into the plan's lines.</summary>
    public ScreenCommand TakeOrdersCommand { get; private set; } = null!;

    /// <summary>Approve: asks who approves it, and approves the saved schedule (control C8).</summary>
    public ScreenCommand ApproveCommand { get; private set; } = null!;

    /// <summary>Revise: the approved schedule's revision goes up one, and it needs approving again.</summary>
    public ScreenCommand ReviseCommand { get; private set; } = null!;

    /// <summary>Print Schedule: the Production Schedule on paper.</summary>
    public ScreenCommand PrintScheduleCommand { get; private set; } = null!;

    /// <summary>Issue Batch Sheets: a numbered sheet for each whole batch of each mix on the approved schedule (step 11).</summary>
    public ScreenCommand IssueSheetsCommand { get; private set; } = null!;

    /// <summary>The saved schedule whose sheets to read; null for none, which drops a read still running.</summary>
    private readonly System.Reactive.Subjects.Subject<int?> _sheetRequests = new();

    private IReadOnlyList<BatchSheet> _sheets = [];

    /// <summary>The schedule's Batch Sheets, voided ones too, by number.</summary>
    public IReadOnlyList<BatchSheet> Sheets
    {
        get => _sheets;
        private set => RaiseAndSetIfChanged(ref _sheets, value);
    }

    /// <summary>"Batch Sheets BS-2026-0001 to BS-2026-0011: 11 issued. …", or what the sheets are waiting for.</summary>
    public string SheetsText => Sheets.Where(s => s.VoidedAt is null).ToList() is { Count: > 0 } standing
        ? $"Batch Sheets {standing[0].Number}" + (standing.Count > 1 ? $" to {standing[^1].Number}" : string.Empty)
            + $": {standing.Count} issued. Weigh them on Prepare, from the schedule's Batch Sheets, which prints them."
        : IsApproved ? "No Batch Sheets yet: Issue Batch Sheets." : "Batch Sheets are issued once the schedule is approved.";

    private string? _approverToPick;

    /// <summary>
    /// Who approves it, picked from the active Production Supervisors before Approve: not whoever prepared it, who isn't
    /// offered.
    /// </summary>
    public string? ApproverToPick
    {
        get => _approverToPick;
        set => RaiseAndSetIfChanged(ref _approverToPick, value);
    }

    /// <summary>The Production Supervisors who can approve it: everyone but whoever prepared it.</summary>
    public IReadOnlyList<string> Approvers => [.. _view.Supervisors.Where(s => !string.Equals(s, PreparedBy.Trim(), StringComparison.OrdinalIgnoreCase))];

    private void StartSchedule()
    {
        _ordersDay = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime).AddDays(1);
        TakeOrdersCommand = new ScreenCommand(() => RunSafelyAsync(TakeOrdersAsync), () => !IsApproved);
        ApproveCommand = new ScreenCommand(
            () => RunSaveAsync(ApproveAsync), () => ScheduleNumber is not null && !IsApproved && !History.IsDirty && ApproverToPick is not null);
        ReviseCommand = new ScreenCommand(() => RunSaveAsync(ReviseAsync), () => IsApproved && !History.IsDirty);
        PrintScheduleCommand = new ScreenCommand(() => RunSafelyAsync(() => _view.PrintSchedule(SchedulePrintout())), () => IsSchedule && Lines.Count > 0);
        IssueSheetsCommand = new ScreenCommand(
            () => RunSaveAsync(IssueSheetsAsync),
            () => IsApproved && !History.IsDirty && !Sheets.Any(s => s.VoidedAt is null && s.ScheduleRevision == Revision));
        LoadLatest(_sheetRequests, async (id, cancellation) =>
        {
            if (id is not { } plan)
            {
                return;
            }

            var sheets = await _plans.GetSheetsAsync(plan, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Sheets = sheets;
        });
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Sheets))
            {
                RaisePropertyChanged(nameof(SheetsText));
                IssueSheetsCommand.Refresh();
            }
        };
    }

    private async Task TakeOrdersAsync()
    {
        var day = OrdersDay;
        var orders = await _view.OrdersForScheduleAsync(day, EditingId);
        if (orders.Count == 0)
        {
            throw new BusinessRuleException(
                $"There are no accepted orders for {day.ToString("ddd d MMM", CultureInfo.CurrentCulture)} that aren't on another plan.");
        }

        var kept = Lines.ToDictionary(l => l.ProductId, l => (l.Shift, l.LineOrOven));
        AsUndoStep(() =>
        {
            MakeOn = day;
            _halfBatches = false;
            RaisePropertyChanged(nameof(HalfBatches));
            if (PlanName.Trim().Length == 0)
            {
                PlanName = day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture);
            }

            ReplaceOrders(orders.Select(o => o.Id));
            ReplaceLines(ConsolidationRules.Combine(orders).Select(l =>
                kept.TryGetValue(l.ProductId, out var at)
                    ? new PlanLineSnapshot(l.ProductId, l.ProductName, l.Quantity, null, null, at.Shift, at.LineOrOven)
                    : new PlanLineSnapshot(l.ProductId, l.ProductName, l.Quantity, null, null)));
        });
        Replan();
        SuccessMessage = orders.Count == 1 ? "1 order was taken into the plan." : $"{orders.Count} orders were taken into the plan.";
    }

    private async Task ApproveAsync()
    {
        var saved = await _plans.ApproveAsync(EditingId, SavedVersionToSend ?? 0, ApproverToPick ?? string.Empty, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ShowSavedAsync(saved, $"{saved.ScheduleNumber} was approved.");
    }

    private async Task ReviseAsync()
    {
        var saved = await _plans.ReviseAsync(EditingId, SavedVersionToSend ?? 0, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ShowSavedAsync(saved, $"{saved.ScheduleNumber} is revision {saved.Revision}: change it, save it, and have it approved again.");
    }

    private async Task IssueSheetsAsync()
    {
        var drafts = BatchSheetRules.Drafts(
            _sheet.Mixes.Select(m => new MixToIssue(
                m.SubAssemblyId,
                m.Name,
                m.Batches,
                m.For,
                m.ProductIds ?? [],
                _view.Planning.AllergensOf(m.LinesPerBatch.Select(l => l.IngredientId)),
                string.Join(", ", (m.ProductIds ?? []).Select(id => _view.Planning.Products.GetValueOrDefault(id)?.VersionText).OfType<string>()))),
            _sheet.Prepared.Select(p => new PreparedToIssue(
                p.IngredientId, p.SubAssemblyId, p.Name, p.Grams, _view.Planning.AllergensOf([p.IngredientId, .. p.Lines.Select(l => l.IngredientId)]))),
            [.. Orders.Select(o => new OrderServed(o.OrderNumber, o.ProductIds))]);
        var issued = await _plans.IssueSheetsAsync(EditingId, SavedVersionToSend ?? 0, drafts, _clock.GetLocalNow().DateTime, CancellationToken.None);
        var sheets = await _plans.GetSheetsAsync(EditingId, CancellationToken.None);

        // A read the approval started can still be running, and would put back that there were none.
        _sheetRequests.OnNext(null);
        Sheets = sheets;
        SuccessMessage = issued.Count == 1
            ? $"Batch Sheet {issued[0].Number} was issued. Weigh it on Prepare, which prints it."
            : $"Batch Sheets {issued[0].Number} to {issued[^1].Number} were issued. Weigh them on Prepare, which prints them.";
    }

    private async Task ShowSavedAsync(SavedPlan saved, string said)
    {
        await LoadCommand.ExecuteAsync();
        var fresh = _view.List.Rows.FirstOrDefault(p => p.Id == saved.Id) ?? saved;
        SelectedRow = fresh;
        LoadIntoForm(fresh);
        SuccessMessage = said;
    }

    /// <summary>The schedule's fields as saved, or none for a new plan.</summary>
    private void LoadSchedule(SavedPlan? plan)
    {
        ApproverToPick = null;
        ScheduleNumber = plan?.ScheduleNumber;
        Revision = plan?.Revision ?? 0;
        PreparedBy = plan?.PreparedBy ?? string.Empty;
        ApprovedBy = plan?.ApprovedBy;
        ApprovedAt = plan?.ApprovedAt;
        ReplaceOrders(plan?.Orders.Select(o => o.ProductionOrderId) ?? []);
        if (plan?.MakeOn is { } day)
        {
            OrdersDay = day;
        }

        if (plan?.ScheduleNumber is not null)
        {
            _sheetRequests.OnNext(plan.Id);
        }
        else
        {
            _sheetRequests.OnNext(null);
            Sheets = [];
        }

        RaisePropertyChanged(nameof(ScheduleText));
    }

    private void ReplaceOrders(IEnumerable<int> orderIds)
    {
        Orders.Clear();
        foreach (var id in orderIds)
        {
            Orders.Add(_view.OrderRow(id));
        }

        RaisePropertyChanged(nameof(IsSchedule));
    }

    /// <summary>The schedule on paper, as the form shows it now.</summary>
    private SchedulePrintout SchedulePrintout() => new(
        ScheduleNumber ?? "Not saved yet",
        Revision,
        PlanName.Trim(),
        MakeOn,
        [.. Orders],
        [
            .. Lines.Select(l =>
            {
                var serving = Orders.Where(o => o.ProductIds.Contains(l.ProductId)).ToList();
                var readyBy = serving.Select(o => o.NeededAt).Where(t => t is not null).Min();
                return new SchedulePrintLine(
                    l.ProductName,
                    l.Units,
                    string.Join(", ", serving.Select(o => o.OrderNumber)),
                    readyBy?.ToString("h:mm tt", CultureInfo.CurrentCulture) ?? string.Empty,
                    l.Shift,
                    l.LineOrOven,
                    _view.Planning.Products.GetValueOrDefault(l.ProductId) is { RecipeVersion: { } version } product
                        ? string.Create(CultureInfo.CurrentCulture, $"v{version}, {product.RecipeVersionSavedAt:d MMM yyyy}")
                        : string.Empty);
            }),
        ],
        [
            .. _sheet.Mixes
                .Select(m => new ScheduleMixLine(m.Name, m.Batches, m.For, m.Spare, string.Join(", ", _view.Planning.AllergensOf(m.LinesPerBatch.Select(l => l.IngredientId)))))
                .OrderBy(m => m.Allergens.Length > 0),
        ],
        _view.RecipesAsOf,
        PreparedBy.Trim().Length == 0 ? null : PreparedBy.Trim(),
        ApprovedBy,
        ApprovedAt,
        _clock.GetLocalNow().DateTime);
}
