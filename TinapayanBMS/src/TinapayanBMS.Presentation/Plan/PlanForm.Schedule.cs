using System.Collections.ObjectModel;
using System.Globalization;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Orders;
using TinapayanBMS.Presentation.Shared;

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
        set => RaiseAndSetIfChanged(ref _preparedBy, value ?? string.Empty);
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

    /// <summary>Asked who approves the schedule; null when cancelled.</summary>
    public Interaction<TextPromptRequest, string?> AskText { get; } = new();

    private void StartSchedule()
    {
        _ordersDay = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime).AddDays(1);
        TakeOrdersCommand = new ScreenCommand(() => RunSafelyAsync(TakeOrdersAsync), () => !IsApproved);
        ApproveCommand = new ScreenCommand(() => RunSaveAsync(ApproveAsync), () => ScheduleNumber is not null && !IsApproved && !History.IsDirty);
        ReviseCommand = new ScreenCommand(() => RunSaveAsync(ReviseAsync), () => IsApproved && !History.IsDirty);
        PrintScheduleCommand = new ScreenCommand(() => RunSafelyAsync(() => _view.PrintSchedule(SchedulePrintout())), () => IsSchedule && Lines.Count > 0);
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
        var approvedBy = await AskText.Handle(new TextPromptRequest(
            $"Approve {ScheduleNumber}",
            "Approved by",
            string.Empty,
            "The Production Supervisor approves the schedule, checked against people, ovens, materials, chiller space, allergens and the high-risk products' timing. Whoever prepared it doesn't."));
        if (string.IsNullOrWhiteSpace(approvedBy))
        {
            return;
        }

        var saved = await _plans.ApproveAsync(EditingId, SavedVersionToSend ?? 0, approvedBy, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ShowSavedAsync(saved, $"{saved.ScheduleNumber} was approved.");
    }

    private async Task ReviseAsync()
    {
        var saved = await _plans.ReviseAsync(EditingId, SavedVersionToSend ?? 0, CancellationToken.None);
        await ShowSavedAsync(saved, $"{saved.ScheduleNumber} is revision {saved.Revision}: change it, save it, and have it approved again.");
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
                    l.LineOrOven);
            }),
        ],
        [.. _sheet.Mixes.Select(m => new ScheduleMixLine(m.Name, m.Batches, m.For, m.Spare))],
        _view.RecipesAsOf,
        PreparedBy.Trim().Length == 0 ? null : PreparedBy.Trim(),
        ApprovedBy,
        ApprovedAt,
        _clock.GetLocalNow().DateTime);
}
