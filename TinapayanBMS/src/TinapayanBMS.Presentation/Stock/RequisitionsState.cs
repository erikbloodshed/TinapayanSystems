using System.Globalization;
using System.Reactive.Linq;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Mms;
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

    public bool IsCountedIn => Release.CountedInAt is not null;

    private decimal? _countedIn = release.CountedInGrams ?? release.ReleasedGrams;

    public decimal? CountedIn
    {
        get => _countedIn;
        set => RaiseAndSetIfChanged(ref _countedIn, value);
    }

    public string ExpiryText => StockRules.ExpiryText(Release.Expiry);

    public string ReleasedText => Release.ReleasedGrams.ToString("#,0.#", CultureInfo.CurrentCulture);

    /// <summary>Who counted it in, and whether the warehouse has been told of what was missing.</summary>
    public string CountedInText => Release switch
    {
        { CountedInAt: null } => string.Empty,
        { ReturnId: not null, ReturnSentAt: null } => $"{Release.CountedInBy}: short, and MMS hasn't been told yet",
        { ReturnId: not null } => $"{Release.CountedInBy}: short, with the warehouse to look into",
        _ => Release.CountedInBy!,
    };
}

/// <summary>
/// Stock → Requisitions (SOP-PRD-001, steps 11–13, controls C9 and C10): a Material Requisition &amp; Transfer slip issued by
/// the Production Planner for an approved schedule with its requirement, and sent to the warehouse, TinapayanMMS, whose people
/// approve and release it; each lot released counted in at pre-weigh by a Storekeeper, and what didn't arrive told back.
/// MMS is asked how the open ones stand as the tab opens and on Refresh.
/// </summary>
public sealed class RequisitionsState : ScreenState
{
    private readonly WarehouseRequisitions _requisitions;
    private readonly ISavedPlanRepository _plans;
    private readonly IMaterialRequirementRepository _requirements;
    private readonly IStaffRepository _staff;

    public RequisitionsState(
        WarehouseRequisitions requisitions, ISavedPlanRepository plans, IMaterialRequirementRepository requirements, IStaffRepository staff, ILogger logger)
        : base(logger)
    {
        _requisitions = requisitions;
        _plans = plans;
        _requirements = requirements;
        _staff = staff;
        LoadCommand = new ScreenCommand(LoadAsync);
        IssueCommand = new ScreenCommand(() => RunSafelyAsync(IssueAsync), () => ScheduleToIssue is not null && RequestedBy is not null);
        SendCommand = new ScreenCommand(() => RunSafelyAsync(SendAsync), () => Step == RequisitionStep.ToSend && Selected!.ReplacedBy is null);
        CancelCommand = new ScreenCommand(
            () => RunSafelyAsync(CancelAsync),
            () => Step is RequisitionStep.ToApprove or RequisitionStep.ToRelease or RequisitionStep.Rejected && Selected!.Releases.Count == 0);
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
            // The same slip read again (MMS has answered) keeps a count being typed.
            var typed = value is not null && Releases.Count > 0 && Releases[0].Release.MaterialRequisitionId == value.Id
                ? Releases.Where(r => !r.IsCountedIn).ToDictionary(r => r.Id, r => r.CountedIn)
                : [];
            if (RaiseAndSetIfChanged(ref _selected, value))
            {
                Releases = value is null ? [] : [.. value.Releases.Select(r => RowOf(r, typed))];
                RaisePropertyChanged(nameof(Step));
                SendCommand.Refresh();
                CancelCommand.Refresh();
                CountInCommand.Refresh();
            }
        }
    }

    public RequisitionStep? Step => Selected is { } requisition ? RequisitionRules.StepOf(requisition) : null;

    private string? _trouble;

    /// <summary>Why MMS couldn't be asked the last time, so what shows is as it last said; null when it was.</summary>
    public string? Trouble
    {
        get => _trouble;
        private set => RaiseAndSetIfChanged(ref _trouble, value);
    }

    private IReadOnlyList<ReleaseRow> _releases = [];

    public IReadOnlyList<ReleaseRow> Releases
    {
        get => _releases;
        private set => RaiseAndSetIfChanged(ref _releases, value);
    }

    private IReadOnlyList<SavedPlan> _schedules = [];

    /// <summary>The approved schedules whose revision has its requirement and no slip standing.</summary>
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

    private IReadOnlyList<string> _storekeepers = [];

    public IReadOnlyList<string> Storekeepers
    {
        get => _storekeepers;
        private set => RaiseAndSetIfChanged(ref _storekeepers, value);
    }

    /// <summary>Reads the slips, then asks MMS how the open ones stand: what's kept here shows meanwhile.</summary>
    public ScreenCommand LoadCommand { get; }

    public ScreenCommand IssueCommand { get; }

    /// <summary>Sends a slip again that MMS hasn't said it has.</summary>
    public ScreenCommand SendCommand { get; }

    /// <summary>Cancels a slip in MMS that nothing has been released against.</summary>
    public ScreenCommand CancelCommand { get; }

    public ScreenCommand CountInCommand { get; }

    /// <summary>Asked why a slip is cancelled; null when it isn't after all.</summary>
    public Interaction<TextPromptRequest, string?> AskText { get; } = new();

    public void Pick(MaterialRequisition requisition) => Selected = requisition;

    public static string StepText(MaterialRequisition requisition) => RequisitionRules.StepText(RequisitionRules.StepOf(requisition));

    public static string Grams(decimal grams) => grams == 0m ? "–" : grams.ToString("#,0.#", CultureInfo.CurrentCulture);

    public static string StampText(string? by, DateTime? at) =>
        by is null ? "Not yet" : $"{by}, {at!.Value.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}";

    /// <summary>What the step under way waits for, and for whom, with MMS's own words when it gave any.</summary>
    public static string StepNote(MaterialRequisition requisition)
    {
        var reason = requisition.WarehouseReason is { } why ? $" {why}" : string.Empty;
        var by = requisition.DecidedBy is { } name ? $" by {name}" : string.Empty;
        if (RequisitionRules.IsReplaced(requisition))
        {
            return "Another took its place. It's called off in TinapayanMMS as soon as MMS Server answers.";
        }

        var cut = RequisitionRules.Cut(requisition) is { Count: > 0 } less ? $" The warehouse approved less than was asked for: {string.Join(", ", less.Select(l => l.MaterialName))}." : string.Empty;
        return RequisitionRules.StepOf(requisition) switch
        {
            RequisitionStep.ToSend => "The warehouse doesn't have it yet. Send Again once MMS Server answers: it's filed once, however often it's sent.",
            RequisitionStep.ToApprove => "Someone with the Approve right in TinapayanMMS approves it, or cuts it, on its Requisitions screen.",
            RequisitionStep.ToRelease => $"Approved{by}. The warehouse releases it in TinapayanMMS, earliest expiry first.{cut}",
            RequisitionStep.ToCountIn =>
                $"Count each lot in against the slip: quantity, lot and expiry. What didn't come is told to the warehouse, which looks into it and puts back what it finds.{cut}",
            RequisitionStep.Rejected => $"Rejected in TinapayanMMS{by}.{reason} Issue another for the schedule, or put this one right there.",
            RequisitionStep.Cancelled => $"Cancelled.{reason}",
            _ when !RequisitionRules.AsksTheWarehouse(requisition) => "Nothing to transfer: pre-weigh's stock covers it all.",
            _ when RequisitionRules.StatusOf(requisition) == MmsRequisitionStatus.ClosedShort => $"Closed short in TinapayanMMS: the rest won't be released.{reason} Issue another for the schedule if it's still needed.",
            _ => $"Everything released is counted in.{cut}",
        };
    }

    private static ReleaseRow RowOf(MaterialRequisitionRelease release, Dictionary<int, decimal?> typed)
    {
        var row = new ReleaseRow(release);
        if (!row.IsCountedIn && typed.TryGetValue(release.Id, out var before))
        {
            row.CountedIn = before;
        }

        return row;
    }

    private async Task LoadAsync()
    {
        await LoadSafelyAsync(ReadAsync);

        // Counted as this screen's work, so a test waits for it; the slips are there to read while MMS is asked.
        _ = Work.RunAsync(() => RunSafelyAsync(AskAsync));
    }

    private async Task AskAsync()
    {
        Trouble = await _requisitions.RefreshAsync(CancellationToken.None);
        await ReadAsync();
    }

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
                        && !requisitions.Any(r => r.SavedPlanId == p.Id && r.ScheduleRevision == p.Revision && RequisitionRules.Stands(r)))
                    .OrderByDescending(p => p.MakeOn),
            ];
            if (ScheduleToIssue is { } picked)
            {
                ScheduleToIssue = SchedulesToIssue.FirstOrDefault(p => p.Id == picked.Id);
            }

            Planners = StaffRules.Holding(staff, StaffRoles.ProductionPlanner);
            Storekeepers = StaffRules.Holding(staff, StockRules.Custodian);
            var keep = Selected?.Id;
            _selected = null;
            Selected = requisitions.FirstOrDefault(r => r.Id == keep) ?? (requisitions.Count > 0 ? requisitions[0] : null);
        });
    }

    private async Task IssueAsync()
    {
        var plan = ScheduleToIssue!;
        MaterialRequisition slip;
        string? notSent;
        try
        {
            (slip, notSent) = await _requisitions.IssueAsync(plan.Id, Shift, RequestedBy!, CancellationToken.None);
        }
        catch
        {
            // What was cancelled for it is cancelled all the same.
            await ReadAsync();
            throw;
        }

        ScheduleToIssue = null;
        Shift = string.Empty;
        await ReadAsync();
        Selected = Requisitions.FirstOrDefault(r => r.Id == slip.Id);
        if (notSent is not null)
        {
            throw new MmsUnavailableException($"{plan.ScheduleNumber}'s requisition was issued, but the warehouse doesn't have it yet. {notSent} Then press Send Again.");
        }

        var transfer = slip.Lines.Count(l => l.ToTransferGrams > 0m);
        SuccessMessage = transfer == 0
            ? $"{plan.ScheduleNumber}'s requisition was issued: pre-weigh's stock covers it all."
            : $"{Selected?.Number} was sent to the warehouse for {plan.ScheduleNumber}: {transfer} material{(transfer == 1 ? string.Empty : "s")}. It waits for approval in TinapayanMMS.";
    }

    private async Task SendAsync()
    {
        string? notSent;
        try
        {
            notSent = await _requisitions.SendAsync(Selected!, CancellationToken.None);
        }
        finally
        {
            await ReadAsync();
        }

        if (notSent is not null)
        {
            throw new MmsUnavailableException(notSent);
        }

        SuccessMessage = $"{Selected?.Number} was sent to the warehouse. It waits for approval in TinapayanMMS.";
    }

    private async Task CancelAsync()
    {
        var slip = Selected!;
        var reason = await AskText.Handle(new TextPromptRequest(
            "Cancel the Requisition", "Reason", string.Empty, "Why the warehouse needn't release it. It stays on record there with its reason."));
        if (string.IsNullOrWhiteSpace(reason))
        {
            return;
        }

        await _requisitions.CancelAsync(slip, reason, CancellationToken.None);
        await ReadAsync();
        SuccessMessage = $"{slip.Number} was cancelled.";
    }

    private async Task CountInAsync()
    {
        var slip = Selected!;
        var arrived = Releases.Where(r => !r.IsCountedIn).ToList();
        await _requisitions.CountInAsync(slip, arrived.ToDictionary(r => r.Id, r => r.CountedIn), CountedInBy!, CancellationToken.None);
        CountedInBy = null;
        var missing = arrived.Count(r => r.CountedIn < r.Release.ReleasedGrams);
        await AskAsync();
        var told = Trouble is null ? "which the warehouse has been told of" : "which the warehouse is told of once MMS Server answers";
        SuccessMessage = $"{slip.Number} was counted in at pre-weigh" + (missing == 0 ? "." : $"; {missing} lot{(missing == 1 ? string.Empty : "s")} short, {told}.");
    }
}
