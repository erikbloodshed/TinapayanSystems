using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>A lot released against the picked slip, with the grams to count in typed beside it (what was released, to start with).</summary>
public sealed class ReleaseRow(MaterialRequisitionRelease release) : ObservableState
{
    public MaterialRequisitionRelease Release { get; } = release;

    public int Id => Release.Id;

    private decimal? _countedIn = release.CountedInGrams ?? release.ReleasedGrams;

    public decimal? CountedIn
    {
        get => _countedIn;
        set => RaiseAndSetIfChanged(ref _countedIn, value);
    }

    public string ExpiryText => Release.Expiry.ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    public string ReleasedText => Release.ReleasedGrams.ToString("#,0.#", CultureInfo.CurrentCulture);
}

/// <summary>
/// Stock → Requisitions (SOP-PRD-001, steps 11–13, controls C9 and C10): a Material Requisition &amp; Transfer slip issued by
/// the Production Planner for an approved schedule with its requirement; released by the P&amp;W Officer, the lots picked
/// earliest expiry first; counted in at pre-weigh by a Storekeeper, what didn't arrive going back onto its card.
/// </summary>
public sealed class RequisitionsState : ScreenState
{
    private readonly IRequisitionRepository _requisitions;
    private readonly ISavedPlanRepository _plans;
    private readonly IMaterialRequirementRepository _requirements;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;

    public RequisitionsState(
        IRequisitionRepository requisitions, ISavedPlanRepository plans, IMaterialRequirementRepository requirements, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _requisitions = requisitions;
        _plans = plans;
        _requirements = requirements;
        _staff = staff;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        IssueCommand = new ScreenCommand(() => RunSafelyAsync(IssueAsync), () => ScheduleToIssue is not null && RequestedBy is not null);
        ReleaseCommand = new ScreenCommand(() => RunSafelyAsync(ReleaseAsync), () => Step == RequisitionStep.ToRelease && ReleasedBy is not null);
        CountInCommand = new ScreenCommand(() => RunSafelyAsync(CountInAsync), () => Step == RequisitionStep.ToCountIn && CountedInBy is not null);
    }

    private IReadOnlyList<MaterialRequisition> _list = [];

    public IReadOnlyList<MaterialRequisition> Requisitions
    {
        get => _list;
        private set => RaiseAndSetIfChanged(ref _list, value);
    }

    private MaterialRequisition? _selected;

    public MaterialRequisition? Selected
    {
        get => _selected;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selected, value))
            {
                Releases = value is null ? [] : [.. value.Releases.Select(r => new ReleaseRow(r))];
                RaisePropertyChanged(nameof(Step));
                ReleaseCommand.Refresh();
                CountInCommand.Refresh();
            }
        }
    }

    public RequisitionStep? Step => Selected is { } requisition ? RequisitionRules.StepOf(requisition) : null;

    private IReadOnlyList<ReleaseRow> _releases = [];

    public IReadOnlyList<ReleaseRow> Releases
    {
        get => _releases;
        private set => RaiseAndSetIfChanged(ref _releases, value);
    }

    private IReadOnlyList<SavedPlan> _schedules = [];

    /// <summary>The approved schedules whose revision has its requirement and no slip yet.</summary>
    public IReadOnlyList<SavedPlan> SchedulesToIssue
    {
        get => _schedules;
        private set => RaiseAndSetIfChanged(ref _schedules, value);
    }

    private SavedPlan? _scheduleToIssue;

    public SavedPlan? ScheduleToIssue
    {
        get => _scheduleToIssue;
        set
        {
            if (RaiseAndSetIfChanged(ref _scheduleToIssue, value))
            {
                IssueCommand.Refresh();
            }
        }
    }

    private string _shift = string.Empty;

    public string Shift
    {
        get => _shift;
        set => RaiseAndSetIfChanged(ref _shift, value ?? string.Empty);
    }

    private string? _requestedBy;

    public string? RequestedBy
    {
        get => _requestedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _requestedBy, value))
            {
                IssueCommand.Refresh();
            }
        }
    }

    private string? _releasedBy;

    public string? ReleasedBy
    {
        get => _releasedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _releasedBy, value))
            {
                ReleaseCommand.Refresh();
            }
        }
    }

    private string? _countedInBy;

    public string? CountedInBy
    {
        get => _countedInBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _countedInBy, value))
            {
                CountInCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<string> _planners = [];

    public IReadOnlyList<string> Planners
    {
        get => _planners;
        private set => RaiseAndSetIfChanged(ref _planners, value);
    }

    private IReadOnlyList<string> _officers = [];

    public IReadOnlyList<string> Officers
    {
        get => _officers;
        private set => RaiseAndSetIfChanged(ref _officers, value);
    }

    private IReadOnlyList<string> _storekeepers = [];

    public IReadOnlyList<string> Storekeepers
    {
        get => _storekeepers;
        private set => RaiseAndSetIfChanged(ref _storekeepers, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand IssueCommand { get; }

    public ScreenCommand ReleaseCommand { get; }

    public ScreenCommand CountInCommand { get; }

    public void Pick(MaterialRequisition requisition) => Selected = requisition;

    public static string StepText(MaterialRequisition requisition) => RequisitionRules.StepText(RequisitionRules.StepOf(requisition));

    public static string Grams(decimal grams) => grams == 0m ? "–" : grams.ToString("#,0.#", CultureInfo.CurrentCulture);

    public static string StampText(string? by, DateTime? at) =>
        by is null ? "Not yet" : $"{by}, {at!.Value.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}";

    private async Task ReadAsync()
    {
        var requisitions = await _requisitions.GetAllAsync(CancellationToken.None);
        var plans = await _plans.GetAllAsync(CancellationToken.None);
        var requirements = await _requirements.GetAllAsync(CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            Requisitions = requisitions;
            SchedulesToIssue =
            [
                .. plans.Where(p => p.ApprovedAt is not null
                        && requirements.Any(r => r.SavedPlanId == p.Id && r.ScheduleRevision == p.Revision)
                        && !requisitions.Any(r => r.SavedPlanId == p.Id && r.ScheduleRevision == p.Revision))
                    .OrderByDescending(p => p.MakeOn),
            ];
            if (ScheduleToIssue is { } picked)
            {
                ScheduleToIssue = SchedulesToIssue.FirstOrDefault(p => p.Id == picked.Id);
            }

            Planners = StaffRules.Holding(staff, StaffRoles.ProductionPlanner);
            Officers = StaffRules.Holding(staff, StaffRoles.PurchasingAndWarehouseOfficer);
            Storekeepers = StaffRules.Holding(staff, StockRules.CustodianOf(StockStore.PreWeigh));
            var keep = Selected?.Id;
            _selected = null;
            Selected = requisitions.FirstOrDefault(r => r.Id == keep) ?? (requisitions.Count > 0 ? requisitions[0] : null);
        });
    }

    private async Task IssueAsync()
    {
        var issued = await _requisitions.IssueAsync(ScheduleToIssue!.Id, Shift, RequestedBy!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        ScheduleToIssue = null;
        Shift = string.Empty;
        await ReadAsync();
        Selected = Requisitions.FirstOrDefault(r => r.Id == issued.Id);
        var transfer = issued.Lines.Count(l => l.ToTransferGrams > 0m);
        SuccessMessage = $"{issued.Number} was issued for {issued.ScheduleNumber}: "
            + (transfer == 0 ? "pre-weigh's stock covers it all." : $"{transfer} material{(transfer == 1 ? string.Empty : "s")} to transfer from primary storage.");
    }

    private async Task ReleaseAsync()
    {
        var requisition = Selected!;
        await _requisitions.ReleaseAsync(requisition.Id, requisition.Version, ReleasedBy!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        ReleasedBy = null;
        await ReadAsync();
        SuccessMessage = $"{requisition.Number} was released, earliest expiry first. A Storekeeper counts it in at pre-weigh.";
    }

    private async Task CountInAsync()
    {
        var requisition = Selected!;
        var counts = Releases.ToDictionary(r => r.Id, r => r.CountedIn);
        await _requisitions.CountInAsync(requisition.Id, requisition.Version, counts, CountedInBy!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        CountedInBy = null;
        var short_ = Releases.Count(r => r.CountedIn < r.Release.ReleasedGrams);
        await ReadAsync();
        SuccessMessage = $"{requisition.Number} was counted in at pre-weigh"
            + (short_ == 0 ? "." : $"; {short_} lot{(short_ == 1 ? string.Empty : "s")} short went back onto primary storage's cards.");
    }
}
