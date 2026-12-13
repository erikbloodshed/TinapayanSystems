using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>A line of the picked requirement: its grams needed, and each store's count to type beside its cards' balance.</summary>
public sealed class RequirementLineRow(MaterialRequirementLine line) : ObservableState
{
    public MaterialRequirementLine Line { get; } = line;

    public int Id => Line.Id;

    private decimal? _preWeigh = line.PreWeighCounted;

    public decimal? PreWeigh
    {
        get => _preWeigh;
        set => RaiseAndSetIfChanged(ref _preWeigh, value);
    }

    private decimal? _primary = line.PrimaryCounted;

    public decimal? Primary
    {
        get => _primary;
        set => RaiseAndSetIfChanged(ref _primary, value);
    }

    public string RequiredText => Figure(Line.RequiredGrams);

    public string PreWeighCardText => Line.PreWeighCard is { } g ? Figure(g) : string.Empty;

    public string PrimaryCardText => Line.PrimaryCard is { } g ? Figure(g) : string.Empty;

    public bool PreWeighDiffers => MaterialRequirementRules.Differs(Line.PreWeighCounted, Line.PreWeighCard);

    public bool PrimaryDiffers => MaterialRequirementRules.Differs(Line.PrimaryCounted, Line.PrimaryCard);

    public decimal? Shortfall => MaterialRequirementRules.ShortfallOf(Line);

    public string ShortfallText => Shortfall switch
    {
        null => string.Empty,
        0m => "None",
        { } g => Figure(g),
    };

    /// <summary>"PO-2026-0001, by Fri 4 Dec": the purchase raised for its shortfall.</summary>
    public string PurchaseText => Line.PurchaseNumber is { } number
        ? number + (Line.PurchaseNeededBy is { } day ? ", by " + day.ToString("ddd d MMM", CultureInfo.CurrentCulture) : string.Empty)
        : string.Empty;

    private static string Figure(decimal grams) => grams.ToString("#,0.#", CultureInfo.CurrentCulture);
}

/// <summary>
/// Stock → Requirements (SOP-PRD-001, steps 5–6, controls C4 and C5): a Production Schedule's Material Requirement worked
/// out from its mixing sheet by a Production Planner, then each store counted against it on the shelf, the pre-weigh
/// department by a Storekeeper and primary storage by the P&amp;W Officer, each count kept beside its cards' balance of the
/// lots in date on the production day. The shortfall is what neither store has; a count that differs from its card is
/// raised on a Stock Adjustment Request.
/// </summary>
public sealed class RequirementsState : ScreenState
{
    private readonly ISavedPlanRepository _plans;
    private readonly IRecipeCopyRepository _copy;
    private readonly IMaterialRequirementRepository _requirements;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;

    public RequirementsState(
        ISavedPlanRepository plans, IRecipeCopyRepository copy, IMaterialRequirementRepository requirements, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _plans = plans;
        _copy = copy;
        _requirements = requirements;
        _staff = staff;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        WorkOutCommand = new ScreenCommand(() => RunSafelyAsync(WorkOutAsync), () => ScheduleToWorkOut is not null && ComputedBy is not null);
        CountPreWeighCommand = new ScreenCommand(() => RunSafelyAsync(() => CountAsync(StockStore.PreWeigh)), () => Selected is not null && PreWeighCountedBy is not null);
        CountPrimaryCommand = new ScreenCommand(() => RunSafelyAsync(() => CountAsync(StockStore.Primary)), () => Selected is not null && PrimaryCountedBy is not null);
    }

    private IReadOnlyList<MaterialRequirement> _list = [];

    /// <summary>Every requirement, newest first.</summary>
    public IReadOnlyList<MaterialRequirement> Requirements
    {
        get => _list;
        private set => RaiseAndSetIfChanged(ref _list, value);
    }

    private MaterialRequirement? _selected;

    public MaterialRequirement? Selected
    {
        get => _selected;
        private set
        {
            var typed = value is not null && Lines.Count > 0 && Lines[0].Line.MaterialRequirementId == value.Id ? Lines.ToDictionary(l => l.Id) : null;
            if (RaiseAndSetIfChanged(ref _selected, value))
            {
                // The same requirement read again (after one store's count is recorded) keeps what was typed for a store not
                // recorded yet, so recording the pre-weigh count doesn't throw away the primary count being typed.
                Lines = value is null
                    ? []
                    : [.. value.Lines.Select(l =>
                    {
                        var row = new RequirementLineRow(l);
                        if (typed?.GetValueOrDefault(l.Id) is { } before)
                        {
                            row.PreWeigh = l.PreWeighCounted ?? before.PreWeigh;
                            row.Primary = l.PrimaryCounted ?? before.Primary;
                        }

                        return row;
                    })];
                CountPreWeighCommand.Refresh();
                CountPrimaryCommand.Refresh();
            }
        }
    }

    private IReadOnlyList<RequirementLineRow> _lines = [];

    public IReadOnlyList<RequirementLineRow> Lines
    {
        get => _lines;
        private set => RaiseAndSetIfChanged(ref _lines, value);
    }

    private IReadOnlyList<SavedPlan> _schedules = [];

    /// <summary>The schedules whose current revision has no requirement yet.</summary>
    public IReadOnlyList<SavedPlan> SchedulesToWorkOut
    {
        get => _schedules;
        private set => RaiseAndSetIfChanged(ref _schedules, value);
    }

    private SavedPlan? _scheduleToWorkOut;

    public SavedPlan? ScheduleToWorkOut
    {
        get => _scheduleToWorkOut;
        set
        {
            if (RaiseAndSetIfChanged(ref _scheduleToWorkOut, value))
            {
                WorkOutCommand.Refresh();
            }
        }
    }

    private string? _computedBy;

    public string? ComputedBy
    {
        get => _computedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _computedBy, value))
            {
                WorkOutCommand.Refresh();
            }
        }
    }

    private string? _preWeighCountedBy;

    public string? PreWeighCountedBy
    {
        get => _preWeighCountedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _preWeighCountedBy, value))
            {
                CountPreWeighCommand.Refresh();
            }
        }
    }

    private string? _primaryCountedBy;

    public string? PrimaryCountedBy
    {
        get => _primaryCountedBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _primaryCountedBy, value))
            {
                CountPrimaryCommand.Refresh();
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

    private IReadOnlyList<string> _officers = [];

    public IReadOnlyList<string> Officers
    {
        get => _officers;
        private set => RaiseAndSetIfChanged(ref _officers, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand WorkOutCommand { get; }

    public ScreenCommand CountPreWeighCommand { get; }

    public ScreenCommand CountPrimaryCommand { get; }

    public void Pick(MaterialRequirement requirement) => Selected = requirement;

    /// <summary>"PS-2026-0001 rev 1 · Sat 5 Dec": a schedule as the Work Out picker names it.</summary>
    public static string ScheduleText(SavedPlan plan) =>
        $"{plan.ScheduleNumber} rev {plan.Revision}" + (plan.MakeOn is { } day ? " · " + day.ToString("ddd d MMM", CultureInfo.CurrentCulture) : string.Empty);

    /// <summary>"To count", "3 short", "Nothing short": where a requirement stands.</summary>
    public static string StatusText(MaterialRequirement requirement)
    {
        if (requirement.PreWeighCountedAt is null || requirement.PrimaryCountedAt is null)
        {
            return requirement.PreWeighCountedAt is null && requirement.PrimaryCountedAt is null ? "To count" : "Counting";
        }

        var short_ = requirement.Lines.Count(l => MaterialRequirementRules.ShortfallOf(l) > 0m);
        return short_ == 0 ? "Nothing short" : $"{short_} short";
    }

    public static string StampText(string? by, DateTime? at) =>
        by is null ? "Not yet" : $"{by}, {at!.Value.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}";

    private async Task ReadAsync()
    {
        var requirements = await _requirements.GetAllAsync(CancellationToken.None);
        var plans = await _plans.GetAllAsync(CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            Requirements = requirements;
            SchedulesToWorkOut =
            [
                .. plans.Where(p => p.ScheduleNumber is not null && !requirements.Any(r => r.SavedPlanId == p.Id && r.ScheduleRevision == p.Revision))
                    .OrderByDescending(p => p.MakeOn),
            ];
            if (ScheduleToWorkOut is { } picked)
            {
                ScheduleToWorkOut = SchedulesToWorkOut.FirstOrDefault(p => p.Id == picked.Id);
            }

            Planners = StaffRules.Holding(staff, StaffRoles.ProductionPlanner);
            Storekeepers = StaffRules.Holding(staff, StockRules.CustodianOf(StockStore.PreWeigh));
            Officers = StaffRules.Holding(staff, StockRules.CustodianOf(StockStore.Primary));
            var keep = Selected?.Id;
            _selected = null;
            Selected = requirements.FirstOrDefault(r => r.Id == keep) ?? (requirements.Count > 0 ? requirements[0] : null);
        });
    }

    private async Task WorkOutAsync()
    {
        var plan = ScheduleToWorkOut!;
        MaterialRequirementRules.EnsureCanWorkOut(plan);
        var data = await _copy.GetPlanningDataAsync(CancellationToken.None);
        var sheet = PlanSheetBuilder.Build([.. plan.Lines.Where(l => l.Units > 0m).Select(l => (l.ProductId, l.Units))], data, plan.HalfBatches);
        var made = await _requirements.CreateAsync(plan.Id, MaterialRequirementRules.Drafts(sheet), ComputedBy!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        ScheduleToWorkOut = null;
        await ReadAsync();
        Selected = Requirements.FirstOrDefault(r => r.Id == made.Id);
        SuccessMessage = $"{made.Number} was worked out for {made.ScheduleNumber}: {made.Lines.Count} raw materials. Count both stores against it.";
    }

    private async Task CountAsync(StockStore store)
    {
        var requirement = Selected!;
        var counts = Lines.ToDictionary(l => l.Id, l => store == StockStore.PreWeigh ? l.PreWeigh : l.Primary);
        var by = store == StockStore.PreWeigh ? PreWeighCountedBy! : PrimaryCountedBy!;
        await _requirements.RecordCountAsync(requirement.Id, requirement.Version, store, counts, by, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ReadAsync();
        var differ = Lines.Count(l => store == StockStore.PreWeigh ? l.PreWeighDiffers : l.PrimaryDiffers);
        SuccessMessage = $"{StockRules.StoreName(store)}'s count was recorded on {requirement.Number}"
            + (differ == 0 ? "." : $". {differ} differ from the cards: raise a Stock Adjustment Request for each, on the Adjustments tab.");
    }
}
