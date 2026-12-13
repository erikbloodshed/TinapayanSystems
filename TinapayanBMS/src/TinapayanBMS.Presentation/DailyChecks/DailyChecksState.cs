using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.DailyChecks;

/// <summary>
/// The Daily Check Log (SOP-PRD-001, section 6): a day's scale checks against their reference weights and chiller
/// temperatures, each within its limit or not and what was done when not, by whoever checked; then QA's review, after which
/// the day is kept as it is.
/// </summary>
public sealed class DailyChecksState : ScreenState
{
    private readonly IDailyCheckRepository _checks;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;

    public DailyChecksState(IDailyCheckRepository checks, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _checks = checks;
        _staff = staff;
        _clock = clock;
        _day = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        _at = TimeOnly.FromDateTime(clock.GetLocalNow().DateTime);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        AddCommand = new ScreenCommand(() => RunSafelyAsync(AddAsync), () => Review is null && CheckedBy is not null && Equipment.Trim().Length > 0);
        ReviewCommand = new ScreenCommand(() => RunSafelyAsync(ReviewAsync), () => Review is null && Checks.Count > 0 && Reviewer is not null);
    }

    public static IReadOnlyList<(DailyCheckKind Kind, string Name)> Kinds { get; } = [(DailyCheckKind.Scale, "Scale"), (DailyCheckKind.Chiller, "Chiller")];

    private DateOnly _day;

    /// <summary>The day the log shows: today to start with.</summary>
    public DateOnly Day
    {
        get => _day;
        set => RaiseAndSetIfChanged(ref _day, value);
    }

    private IReadOnlyList<DailyCheck> _checksOfDay = [];

    public IReadOnlyList<DailyCheck> Checks
    {
        get => _checksOfDay;
        private set => RaiseAndSetIfChanged(ref _checksOfDay, value);
    }

    private DailyCheckReview? _review;

    public DailyCheckReview? Review
    {
        get => _review;
        private set => RaiseAndSetIfChanged(ref _review, value);
    }

    private IReadOnlyList<string> _people = [];

    /// <summary>Anyone on the staff, who may take a reading.</summary>
    public IReadOnlyList<string> People
    {
        get => _people;
        private set => RaiseAndSetIfChanged(ref _people, value);
    }

    private IReadOnlyList<string> _qa = [];

    public IReadOnlyList<string> Qa
    {
        get => _qa;
        private set => RaiseAndSetIfChanged(ref _qa, value);
    }

    // The entry strip: one check to add.
    private DailyCheckKind _kind;

    public DailyCheckKind Kind
    {
        get => _kind;
        set => RaiseAndSetIfChanged(ref _kind, value);
    }

    private TimeOnly _at;

    public TimeOnly At
    {
        get => _at;
        set => RaiseAndSetIfChanged(ref _at, value);
    }

    private string _equipment = string.Empty;

    public string Equipment
    {
        get => _equipment;
        set => RaiseAndSetIfChanged(ref _equipment, value ?? string.Empty);
    }

    private decimal? _expected;

    /// <summary>A scale's reference weight (g), or a chiller's limit (°C).</summary>
    public decimal? Expected
    {
        get => _expected;
        set => RaiseAndSetIfChanged(ref _expected, value);
    }

    private decimal _reading;

    public decimal Reading
    {
        get => _reading;
        set => RaiseAndSetIfChanged(ref _reading, value);
    }

    private bool _isWithin = true;

    public bool IsWithin
    {
        get => _isWithin;
        set => RaiseAndSetIfChanged(ref _isWithin, value);
    }

    private string _actionTaken = string.Empty;

    public string ActionTaken
    {
        get => _actionTaken;
        set => RaiseAndSetIfChanged(ref _actionTaken, value ?? string.Empty);
    }

    private string? _checkedBy;

    public string? CheckedBy
    {
        get => _checkedBy;
        set => RaiseAndSetIfChanged(ref _checkedBy, value);
    }

    private string? _reviewer;

    public string? Reviewer
    {
        get => _reviewer;
        set => RaiseAndSetIfChanged(ref _reviewer, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand AddCommand { get; }

    public ScreenCommand ReviewCommand { get; }

    /// <summary>Another day picked: its log read.</summary>
    public Task PickDayAsync(DateOnly day)
    {
        Day = day;
        return LoadSafelyAsync(ReadAsync);
    }

    public Task DeleteAsync(DailyCheck check) => RunWithConfirmationAsync(
        $"Delete the {check.Equipment} check at {check.At:h:mm tt}?",
        async () =>
        {
            await _checks.DeleteAsync(check.Id, CancellationToken.None);
            await ReadAsync();
        });

    private async Task ReadAsync()
    {
        var day = await _checks.GetDayAsync(Day, CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        ApplyRefresh(() =>
        {
            Checks = day.Checks;
            Review = day.Review;
            People = [.. staff.Where(s => s.IsActive).Select(s => s.Name).Order(StringComparer.CurrentCultureIgnoreCase)];
            Qa = StaffRules.Holding(staff, StaffRoles.QualityAssurance);
        });
    }

    private async Task AddAsync()
    {
        await _checks.AddAsync(
            new DailyCheck
            {
                Day = Day, At = At, Kind = Kind, Equipment = Equipment, Expected = Expected, Reading = Reading, IsWithin = IsWithin,
                ActionTaken = ActionTaken, CheckedBy = CheckedBy ?? string.Empty,
            },
            CancellationToken.None);
        var equipment = Equipment.Trim();
        Equipment = string.Empty;
        Reading = 0m;
        IsWithin = true;
        ActionTaken = string.Empty;
        await ReadAsync();
        SuccessMessage = $"The {equipment} check was added.";
    }

    private async Task ReviewAsync()
    {
        await _checks.ReviewAsync(Day, Reviewer!, _clock.GetLocalNow().DateTime, CancellationToken.None);
        await ReadAsync();
        SuccessMessage = "The day's checks were reviewed.";
    }
}
