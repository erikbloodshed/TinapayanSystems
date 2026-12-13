using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.BatchSheets;

/// <summary>
/// The Batch Sheets screen: an approved schedule's sheets after Prepare has weighed them (SOP-PRD-001, steps 14–17). The
/// picked sheet's kits are recorded by their Storekeepers, line by line (actual weight, lot, expiry); QA check-weighs it
/// (control C11), never whoever weighed; the Production Supervisor releases a passed sheet (C12); the Line Lead receives it,
/// and once a schedule's sheets are all received its orders are released. Each step is signed by someone picked from those
/// holding its role. Find opens a sheet by its number at its address (batch-sheets/7).
/// </summary>
public sealed class BatchSheetsState : ScreenState, IRecordOpener
{
    private readonly IBatchSheetRepository _sheets;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private IReadOnlyList<SheetRow> _all = [];
    private int? _sheetToOpen;

    public BatchSheetsState(IBatchSheetRepository sheets, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _sheets = sheets;
        _staff = staff;
        _clock = clock;
        _show = ShowOptions[0];
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(() => ReadAsync(SelectedSheet?.Id)));
        CheckPassedCommand = new ScreenCommand(() => RunSafelyAsync(() => CheckAsync(passed: true)), () => Can(SheetStep.ToCheck, SheetStep.FailedCheck) && CheckerToPick is not null);
        CheckFailedCommand = new ScreenCommand(() => RunSafelyAsync(() => CheckAsync(passed: false)), () => Can(SheetStep.ToCheck, SheetStep.FailedCheck) && CheckerToPick is not null);
        ReleaseCommand = new ScreenCommand(() => RunSafelyAsync(ReleaseAsync), () => Can(SheetStep.ToRelease) && ReleaserToPick is not null);
        ReceiveCommand = new ScreenCommand(() => RunSafelyAsync(ReceiveAsync), () => Can(SheetStep.ToReceive) && ReceiverToPick is not null);
    }

    public static IReadOnlyList<SheetShowOption> ShowOptions { get; } =
    [
        new("To do", step => step is not (SheetStep.Received or SheetStep.Voided)),
        new("To weigh", step => step == SheetStep.ToWeigh),
        new("To check", step => step is SheetStep.ToCheck or SheetStep.FailedCheck),
        new("To release", step => step == SheetStep.ToRelease),
        new("To receive", step => step == SheetStep.ToReceive),
        new("Received", step => step == SheetStep.Received),
        new("All", _ => true),
    ];

    private SheetShowOption _show;

    public SheetShowOption Show
    {
        get => _show;
        set
        {
            if (RaiseAndSetIfChanged(ref _show, value))
            {
                Rows = [.. _all.Where(r => value.Shows(r.Step))];
            }
        }
    }

    private IReadOnlyList<SheetRow> _rows = [];

    public IReadOnlyList<SheetRow> Rows
    {
        get => _rows;
        private set => RaiseAndSetIfChanged(ref _rows, value);
    }

    private SheetRow? _selectedSheet;

    public SheetRow? SelectedSheet
    {
        get => _selectedSheet;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedSheet, value))
            {
                Kits = value is null ? [] : [.. value.Work.Kits.Select(k => new KitSection(k))];
                CheckerToPick = null;
                CheckNote = string.Empty;
                RaisePropertyChanged(nameof(Checkers));
            }
        }
    }

    private IReadOnlyList<KitSection> _kits = [];

    /// <summary>The picked sheet's kits, a pack each, with their lines to record.</summary>
    public IReadOnlyList<KitSection> Kits
    {
        get => _kits;
        private set => RaiseAndSetIfChanged(ref _kits, value);
    }

    private IReadOnlyList<string> _storekeepers = [];

    public IReadOnlyList<string> Storekeepers
    {
        get => _storekeepers;
        private set => RaiseAndSetIfChanged(ref _storekeepers, value);
    }

    private IReadOnlyList<string> _qa = [];

    /// <summary>QA's staff who can check-weigh the picked sheet: not whoever weighed one of its kits.</summary>
    public IReadOnlyList<string> Checkers => [.. _qa.Where(q => Kits.All(k => !string.Equals(k.Pack.WeighedBy, q, StringComparison.OrdinalIgnoreCase)))];

    private IReadOnlyList<string> _supervisors = [];

    public IReadOnlyList<string> Supervisors
    {
        get => _supervisors;
        private set => RaiseAndSetIfChanged(ref _supervisors, value);
    }

    private IReadOnlyList<string> _lineLeads = [];

    public IReadOnlyList<string> LineLeads
    {
        get => _lineLeads;
        private set => RaiseAndSetIfChanged(ref _lineLeads, value);
    }

    private string? _checkerToPick;

    public string? CheckerToPick
    {
        get => _checkerToPick;
        set => RaiseAndSetIfChanged(ref _checkerToPick, value);
    }

    private string _checkNote = string.Empty;

    /// <summary>What failed, with Failed: for the kit's Storekeeper to correct.</summary>
    public string CheckNote
    {
        get => _checkNote;
        set => RaiseAndSetIfChanged(ref _checkNote, value ?? string.Empty);
    }

    private string? _releaserToPick;

    public string? ReleaserToPick
    {
        get => _releaserToPick;
        set => RaiseAndSetIfChanged(ref _releaserToPick, value);
    }

    private string? _receiverToPick;

    public string? ReceiverToPick
    {
        get => _receiverToPick;
        set => RaiseAndSetIfChanged(ref _receiverToPick, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand CheckPassedCommand { get; }

    public ScreenCommand CheckFailedCommand { get; }

    public ScreenCommand ReleaseCommand { get; }

    public ScreenCommand ReceiveCommand { get; }

    /// <summary>A sheet picked in the list.</summary>
    public void Pick(SheetRow? row) => SelectedSheet = row;

    /// <summary>Record: a kit's lines and its Storekeeper, saved.</summary>
    public Task RecordAsync(KitSection kit) => RunSafelyAsync(async () =>
    {
        var sheet = SelectedSheet!.Work.Sheet;
        await _sheets.RecordAsync(sheet.Id, sheet.Version, kit.Pack.Id, kit.WeighedBy ?? string.Empty, [.. kit.Lines.Select(l => l.ToWeighed())], CancellationToken.None);
        await ReadAsync(sheet.Id);
        SuccessMessage = $"{sheet.Number}'s {kit.Pack.GroupName} kit was recorded.";
    });

    public void OpenRecord(int id)
    {
        if (_all.FirstOrDefault(r => r.Id == id) is { } row)
        {
            if (!Show.Shows(row.Step))
            {
                Show = ShowOptions[^1];
            }

            Pick(row);
            return;
        }

        _sheetToOpen = id;
    }

    public void OpenRecordOnLoad(int id) => _sheetToOpen = id;

    private bool Can(params SheetStep[] steps) => SelectedSheet is { } sheet && steps.Contains(sheet.Step);

    private async Task CheckAsync(bool passed)
    {
        var sheet = SelectedSheet!.Work.Sheet;
        await _sheets.CheckAsync(sheet.Id, sheet.Version, CheckerToPick!, passed, CheckNote, Now(), CancellationToken.None);
        await ReadAsync(sheet.Id);
        SuccessMessage = passed
            ? $"{sheet.Number} passed its check-weigh. The Production Supervisor releases it."
            : $"{sheet.Number} failed its check-weigh: its Storekeeper corrects the kit, records it again, and QA checks it again.";
    }

    private async Task ReleaseAsync()
    {
        var sheet = SelectedSheet!.Work.Sheet;
        await _sheets.ReleaseAsync(sheet.Id, sheet.Version, ReleaserToPick!, Now(), CancellationToken.None);
        await ReadAsync(sheet.Id);
        SuccessMessage = $"{sheet.Number}'s kits were released to the line together.";
    }

    private async Task ReceiveAsync()
    {
        var sheet = SelectedSheet!.Work.Sheet;
        var released = await _sheets.ReceiveAsync(sheet.Id, sheet.Version, ReceiverToPick!, Now(), CancellationToken.None);
        await ReadAsync(sheet.Id);
        SuccessMessage = released.Count == 0
            ? $"{sheet.Number}'s kits were received on the line."
            : $"{sheet.Number}'s kits were received: every sheet of {SelectedSheet?.Work.ScheduleNumber} is back, so its orders were released ({string.Join(", ", released)}).";
    }

    private async Task ReadAsync(int? selectId)
    {
        var work = await _sheets.GetAllAsync(CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        _all = [.. work.Select(w => new SheetRow(w, SheetStepRules.StepOf(w.Sheet, w.Kits)))];
        ApplyRefresh(() =>
        {
            Storekeepers = StaffRules.Holding(staff, StaffRoles.DryStorekeeper | StaffRoles.WetStorekeeper);
            _qa = StaffRules.Holding(staff, StaffRoles.QualityAssurance);
            Supervisors = StaffRules.Holding(staff, StaffRoles.ProductionSupervisor);
            LineLeads = StaffRules.Holding(staff, StaffRoles.LineLead);
            if (_sheetToOpen is { } asked && _all.FirstOrDefault(r => r.Id == asked) is { } wanted && !Show.Shows(wanted.Step))
            {
                _show = ShowOptions[^1];
                RaisePropertyChanged(nameof(Show));
            }

            Rows = [.. _all.Where(r => Show.Shows(r.Step))];
            var id = _sheetToOpen ?? selectId;
            _sheetToOpen = null;
            _selectedSheet = null;
            SelectedSheet = _all.FirstOrDefault(r => r.Id == id);
        });
    }

    private DateTime Now()
    {
        var now = _clock.GetLocalNow().DateTime;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Unspecified);
    }
}
