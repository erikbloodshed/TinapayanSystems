using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>
/// A wastage report's or adjustment's line, typed straight into its table: the item and one of its lots with stock at its
/// place, or (on an adjustment) a new lot named by its number and expiry at a place picked; then the change, typed as the
/// new quantity or the difference (wastage: how much was wasted, and why).
/// </summary>
public sealed class StockAdjustmentLineRow : ObservableRow
{
    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item
    {
        get => _item;
        set
        {
            var was = _item?.Id;
            if (RaiseAndSetIfChanged(ref _item, value) && Lot is { } lot && lot.ItemId != value?.Id)
            {
                Lot = null;
            }

            if (was != value?.Id)
            {
                TypedInUnitId = value?.StandardUnitId;
            }
        }
    }

    /// <summary>
    /// Its item's standard unit as its change was typed (docs/adr/0044): the item read again in another, the save refuses
    /// the line until it's typed again.
    /// </summary>
    public int? TypedInUnitId { get; set; }

    private LotAtPlace? _lot;

    /// <summary>The lot at its place; none, on an adjustment, for a new lot.</summary>
    public LotAtPlace? Lot
    {
        get => _lot;
        set
        {
            if (RaiseAndSetIfChanged(ref _lot, value))
            {
                RaisePropertyChanged(nameof(OnHand));
                RaisePropertyChanged(nameof(After));
                RaisePropertyChanged(nameof(IsNewLot));
            }
        }
    }

    public bool IsNewLot => Lot is null;

    private string _lotNumber = string.Empty;

    /// <summary>A new lot's number.</summary>
    public string LotNumber { get => _lotNumber; set => RaiseAndSetIfChanged(ref _lotNumber, value ?? string.Empty); }

    private DateOnly? _expiry;

    public DateOnly? Expiry { get => _expiry; set => RaiseAndSetIfChanged(ref _expiry, value); }

    private LocationDetail? _location;

    /// <summary>Where a new lot is.</summary>
    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

    private string _sublocation = string.Empty;

    public string Sublocation { get => _sublocation; set => RaiseAndSetIfChanged(ref _sublocation, value ?? string.Empty); }

    /// <summary>What's on hand at the lot and place as the form last read it: 0 for a new lot.</summary>
    public decimal OnHand => Lot?.Quantity ?? 0m;

    private decimal? _change;

    /// <summary>The difference, in standard units: below 0 takes stock out.</summary>
    public decimal? Change
    {
        get => _change;
        set
        {
            if (RaiseAndSetIfChanged(ref _change, value))
            {
                TypedInUnitId = Item?.StandardUnitId;
                RaisePropertyChanged(nameof(After));
                RaisePropertyChanged(nameof(Wasted));
            }
        }
    }

    /// <summary>The new quantity: typing it sets the difference from what's on hand.</summary>
    public decimal? After
    {
        get => Change is { } change ? OnHand + change : null;
        set => Change = value is { } after ? after - OnHand : null;
    }

    /// <summary>How much was wasted, above 0: the difference taken out.</summary>
    public decimal? Wasted
    {
        get => Change is { } change ? -change : null;
        set => Change = value is { } wasted ? -Math.Abs(wasted) : null;
    }

    private WastageReason? _reason;

    public WastageReason? Reason { get => _reason; set => RaiseAndSetIfChanged(ref _reason, value); }

    public bool IsBlank => Item is null && Lot is null && Change is null && LotNumber.Length == 0;

    public StockAdjustmentLineSnapshot ToSnapshot() => new(
        Item?.Id, Lot?.LotId, Lot?.LotNumber ?? LotNumber, Lot is null ? Expiry : Lot.ExpiryDate, Lot?.LocationId ?? Location?.Id, Lot?.Sublocation ?? Sublocation, Change, Reason,
        TypedInUnitId);
}

public sealed record StockAdjustmentLineSnapshot(
    int? ItemId, int? LotId, string LotNumber, DateOnly? ExpiryDate, int? LocationId, string Sublocation, decimal? Change, WastageReason? Reason,
    int? TypedInUnitId = null);

public sealed record StockAdjustmentFormSnapshot(int EditingId, DateOnly AdjustedOn, string Remarks, IReadOnlyList<StockAdjustmentLineSnapshot> Lines)
    : IFormSnapshot<StockAdjustmentFormSnapshot>
{
    private static readonly StockAdjustmentLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(StockAdjustmentFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Wastage or Adjustments view: a wastage report's or adjustment's form with its own undo, its lines typed
/// straight into a table. Save keeps a draft; Post saves it, numbers it (WR or ADJ) and posts it at once, with Stock
/// Control's Edit right: nothing waits for an approval (docs/adr/0041). It only shows after.
/// </summary>
public sealed class StockAdjustmentForm : RecordScreenState<StockAdjustmentFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private readonly StockAdjustmentsState _view;
    private readonly IStockAdjustmentQueries _queries;
    private readonly IStockAdjustmentEditor _editor;
    private readonly CurrentUserState _user;
    private readonly BehaviorSubject<StockAdjustmentSummary?> _picks = new(null);
    private StockAdjustmentDetail? _saved;

    internal StockAdjustmentForm(StockAdjustmentsState view, IStockAdjustmentQueries queries, IStockAdjustmentEditor editor, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        _user = user;
        NewLine = () => Watched(new StockAdjustmentLineRow());
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle)))
            {
                History.RefreshDirty();
            }
        };
        WatchForSave(Lines);
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        LoadLatest(_picks, LoadDetailsAsync);
        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty && AreDetailsReady && IsEditable);
        PostCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(BelowZeroWarning() + PostQuestion, PostAsync),
            () => AreDetailsReady && IsEditable && Lines.Any(l => !l.IsBlank));
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && Number is null && IsEditable);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && IsEditable);
    }

    public AdjustmentKind Kind => _view.Kind;

    public bool IsWastage => Kind == AdjustmentKind.Wastage;

    private string What => IsWastage ? "wastage report" : "adjustment";

    private string PostQuestion => $"Post this {What}? Its lines go into or out of stock at once, and it can't be changed after.";

    public StockControlChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    /// <summary>Saves it, numbers it and posts it: its lines go into or out of stock at once.</summary>
    public ScreenCommand PostCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }


    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? (EditingId == 0 ? $"New {What}" : $"Draft {What}");

    private int? _selectedId;

    public int? SelectedId
    {
        get => _selectedId;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedId, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                _view.FormShowsAnother(this, value is not null);
            }
        }
    }

    private int _editingId;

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

    private bool _areDetailsReady = true;

    public bool AreDetailsReady { get => _areDetailsReady; private set => RaiseAndSetIfChanged(ref _areDetailsReady, value); }

    public AdjustmentStatus Status => _saved?.Status ?? AdjustmentStatus.Draft;

    public string StatusText => Status switch
    {
        AdjustmentStatus.Submitted => "Draft",
        _ => Status.ToString(),
    };

    public bool CanEdit => _user.CanEdit(AccessArea.StockControl);

    /// <summary>A draft the user may change: one submitted for approval before (docs/adr/0041) is a draft too.</summary>
    public bool IsEditable => CanEdit && Status is AdjustmentStatus.Draft or AdjustmentStatus.Submitted;

    public string? Number => _saved?.Number;

    public string? Reason => _saved?.Reason;

    public string? RaisedText => _saved?.CreatedBy;

    /// <summary>Who decided, and when: "Dec 9, 2026 10:11 AM by Quality".</summary>
    public string? DecidedText => _saved is { PostedAt: { } at, PostedBy: var by }
        ? $"{at.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture)} by {by}"
        : null;

    private DateOnly _adjustedOn;

    public DateOnly? AdjustedOnValue
    {
        get => _adjustedOn;
        set
        {
            if (value is { } day && day != _adjustedOn)
            {
                _adjustedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<StockAdjustmentLineRow> Lines { get; } = [];

    public Func<StockAdjustmentLineRow> NewLine { get; }

    private StockAdjustmentLineRow? _selectedLine;

    public StockAdjustmentLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    /// <summary>The items a line picks: on a wastage report, those with stock; on an adjustment, every active one.</summary>
    public IEnumerable<ReceivingItemChoice> ItemsFor(StockAdjustmentLineRow row) =>
        Choices.Items.Where(i => i.Id == row.Item?.Id || (IsWastage ? Choices.Lots.Any(l => l.ItemId == i.Id) : i.IsActive));

    /// <summary>The line's item's lots with stock, each at its place; the line's own lot too, on a posted form.</summary>
    public IEnumerable<LotAtPlace> LotsFor(StockAdjustmentLineRow row) => row.Item is not { } item
        ? []
        : Choices.Lots.Where(l => l.ItemId == item.Id).Concat(row.Lot is { } own && !Choices.Lots.Contains(own) ? [own] : []);

    /// <summary>The locations a new lot can be at: those in use, and its own.</summary>
    public IEnumerable<LocationDetail> LocationsFor(StockAdjustmentLineRow row) => Choices.Locations.Where(l => l.IsActive || l.Id == row.Location?.Id);

    /// <summary>A lot as the picker shows it: "L1 · Warehouse/A1 · 50 kg".</summary>
    public string LotText(LotAtPlace lot) =>
        $"{lot.LotNumber} · {(lot.Sublocation.Length == 0 ? lot.Location : $"{lot.Location}/{lot.Sublocation}")} · {lot.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitOf(lot.ItemId)}";

    /// <summary>
    /// The lines that take a lot below 0 at its place, where the shop allows it: the warning that goes before the question
    /// (StockRules.BelowZeroWarning), empty where nothing does or the shop doesn't allow it, as the server then refuses the
    /// posting anyway (docs/adr/0022). Lines on one lot at one place count together.
    /// </summary>
    private string BelowZeroWarning()
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var below = Lines
            .Where(l => l is { IsBlank: false, Lot: not null } && l.Change < 0m)
            .GroupBy(l => (l.Lot!.LotId, l.Lot!.LocationId, l.Lot!.Sublocation))
            .Select(g => (Lot: g.First().Lot!, Taking: -g.Sum(l => l.Change ?? 0m)))
            .Where(p => p.Taking > p.Lot.Quantity)
            .Select(p => StockRules.BelowZeroLine(
                Choices.Items.FirstOrDefault(i => i.Id == p.Lot.ItemId)?.Name ?? "?", p.Lot.LotNumber, LotPlace(p.Lot), p.Lot.Quantity, p.Taking, UnitOf(p.Lot.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    private static string LotPlace(LotAtPlace lot) => lot.Sublocation.Length == 0 ? lot.Location : $"{lot.Location}/{lot.Sublocation}";

    /// <summary>The standard unit of an item, as the lines' quantities are typed in.</summary>
    public string UnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    /// <summary>The reasons wastage is recorded for.</summary>
    public static IReadOnlyList<WastageReason> Reasons { get; } = Enum.GetValues<WastageReason>();

    public void Pick(StockAdjustmentSummary found)
    {
        if (found.Id != SelectedId || EditingId != found.Id)
        {
            SelectedId = found.Id;
            AreDetailsReady = false;
            _picks.OnNext(found);
        }
    }

    private async Task LoadDetailsAsync(StockAdjustmentSummary? found, CancellationToken cancellationToken)
    {
        if (found is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(found.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(StockAdjustmentDetail detail)
    {
        if (detail.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = detail;
        ApplyRestore(() =>
        {
            EditingId = detail.Id;
            SavedVersion = detail.UpdatedAt;
            Show(new StockAdjustmentFormSnapshot(
                detail.Id, detail.AdjustedOn, detail.Remarks ?? string.Empty,
                [.. detail.Lines.Select(l => new StockAdjustmentLineSnapshot(
                    l.ItemId, l.LotId, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Change, l.WastageReason,
                    Choices.Items.FirstOrDefault(i => i.Id == l.ItemId)?.StandardUnitId))]));
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void RaiseSavedChanged()
    {
        foreach (var name in new[] { nameof(Status), nameof(StatusText), nameof(IsEditable), nameof(Number), nameof(Reason), nameof(RaisedText), nameof(DecidedText), nameof(TabTitle) })
        {
            RaisePropertyChanged(name);
        }
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        if (_view.Form == this)
        {
            _view.List.EndNewRow();
        }

        History.Clear();
        FormVersion++;
        _saved = null;
        ApplyRestore(() =>
        {
            EditingId = 0;
            SavedVersion = null;
            SelectedId = null;
            Show(new StockAdjustmentFormSnapshot(0, _view.Today, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void Show(StockAdjustmentFormSnapshot s)
    {
        EditingId = s.EditingId;
        _adjustedOn = s.AdjustedOn;
        RaisePropertyChanged(nameof(AdjustedOnValue));
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(RowOf(line)));
        }

        SelectedLine = null;
    }

    private StockAdjustmentLineRow RowOf(StockAdjustmentLineSnapshot line)
    {
        var row = new StockAdjustmentLineRow
        {
            Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
            Lot = LotOf(line),
            Reason = line.Reason,
        };
        if (row.Lot is null)
        {
            row.LotNumber = line.LotNumber;
            row.Expiry = line.ExpiryDate;
            row.Location = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId);
            row.Sublocation = line.Sublocation;
        }

        row.Change = line.Change;
        row.TypedInUnitId = line.TypedInUnitId;
        return row;
    }

    // The lot at its place as the choices have it; one with no stock left there (a posted form's) as the line had it; none
    // for a new lot.
    private LotAtPlace? LotOf(StockAdjustmentLineSnapshot line) =>
        line.LotId is not { } lotId ? null
        : Choices.Lots.FirstOrDefault(l => l.LotId == lotId && l.LocationId == line.LocationId && string.Equals(l.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))
            ?? new LotAtPlace(
                line.ItemId ?? 0, lotId, line.LotNumber, line.ExpiryDate, _adjustedOn, line.LocationId ?? 0,
                Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "its place", line.Sublocation, 0m);

    private StockAdjustmentLineRow Watched(StockAdjustmentLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    public StockAdjustmentFormSnapshot Snapshot() => CaptureSnapshot();

    protected override StockAdjustmentFormSnapshot CaptureSnapshot() =>
        new(EditingId, _adjustedOn, Remarks, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(StockAdjustmentFormSnapshot snapshot, StockAdjustmentFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && IsEditable;

    protected override string UnsavedChangesName => _saved?.Number ?? $"the new {What}";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override async Task RevertToSavedAsync()
    {
        if (EditingId != 0)
        {
            LoadIntoForm(await _queries.GetAsync(EditingId, CancellationToken.None));
        }
        else
        {
            StartNew();
        }
    }

    private StockAdjustmentSaveRequest Request() => new(
        new StockAdjustmentDetail(
            EditingId, Kind, null, AdjustmentStatus.Draft, _adjustedOn, Remarks.Trim(), null, 0, null, null, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot()).Select(l => new StockAdjustmentLineDetail(
                l.ItemId ?? 0, l.LotId, l.LotNumber.Trim(), l.ExpiryDate, l.LocationId ?? 0, l.Sublocation.Trim(), 0m, l.Change ?? 0m, IsWastage ? l.Reason : null,
                l.TypedInUnitId))]),
        SavedVersionToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady || !IsEditable)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = $"The draft {What} is saved.";
    }

    private async Task PostAsync()
    {
        await ShowSavedAsync(await _editor.PostAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} is posted: its lines are in stock as it says.";
    }

    private async Task ShowSavedAsync(int id)
    {
        await LoadCommand.ExecuteAsync();
        var detail = await _queries.GetAsync(id, CancellationToken.None);
        SelectedId = id;
        LoadIntoForm(detail);
    }

    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedId };

    internal void TakeLoad(Load load)
    {
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Location = row.Location is { } at ? Choices.Locations.FirstOrDefault(x => x.Id == at.Id) : null;
            if (row.Lot is { } lot)
            {
                row.Lot = LotOf(new StockAdjustmentLineSnapshot(lot.ItemId, lot.LotId, lot.LotNumber, lot.ExpiryDate, lot.LocationId, lot.Sublocation, null, null));
            }
        }

        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
    }

    internal async Task EndLoadAsync(Load load)
    {
        if (load.SavedSince && SelectedId is { } id)
        {
            LoadIntoForm(await _queries.GetAsync(id, CancellationToken.None));
        }

        OpenRecordAskedFor();
    }

    protected override int? FindRecordByName(string text) =>
        _view.Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.Summaries.FirstOrDefault(r => r.Id == id) is not { } found)
        {
            return false;
        }

        Pick(found);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
