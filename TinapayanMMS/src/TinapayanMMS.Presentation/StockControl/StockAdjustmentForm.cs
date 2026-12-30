using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>
/// A wastage report's or adjustment's line, typed straight into its table: the item and one of its places with stock
/// (docs/adr/0049), or (on an adjustment) another place picked; then the change, typed as the new quantity or the difference
/// (wastage: how much was wasted, and why).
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
            if (RaiseAndSetIfChanged(ref _item, value) && Place is { } place && place.ItemId != value?.Id)
            {
                Place = null;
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

    private StockAtPlace? _place;

    /// <summary>One of the item's places with stock; none, on an adjustment, for another place, picked below.</summary>
    public StockAtPlace? Place
    {
        get => _place;
        set
        {
            if (RaiseAndSetIfChanged(ref _place, value))
            {
                RaisePropertyChanged(nameof(OnHand));
                RaisePropertyChanged(nameof(After));
                RaisePropertyChanged(nameof(IsNewPlace));
            }
        }
    }

    public bool IsNewPlace => Place is null;

    private LocationDetail? _location;

    /// <summary>Where another place is.</summary>
    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

    private string _sublocation = string.Empty;

    public string Sublocation { get => _sublocation; set => RaiseAndSetIfChanged(ref _sublocation, value ?? string.Empty); }

    /// <summary>What was on hand as the form was posted or declined, saved with it; none on a draft, which follows the stock.</summary>
    public decimal? Before { get; init; }

    /// <summary>What was on hand before the change: on a draft, at the place as the form last read it, 0 for another place.</summary>
    public decimal OnHand => Before ?? Place?.Quantity ?? 0m;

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

    public bool IsBlank => Item is null && Place is null && Change is null && Location is null;

    public StockAdjustmentLineSnapshot ToSnapshot() => new(
        Item?.Id, Place?.LocationId ?? Location?.Id, Place?.Sublocation ?? Sublocation, Change, Reason, TypedInUnitId, Before);
}

public sealed record StockAdjustmentLineSnapshot(
    int? ItemId, int? LocationId, string Sublocation, decimal? Change, WastageReason? Reason, int? TypedInUnitId = null, decimal? Before = null);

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

    private string PostQuestion => $"Post this {What}? Stock is updated. This can't be undone.";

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

    public string StatusText => StockAdjustmentsState.StatusText(Status);

    public FormTone StatusTone => StockAdjustmentsState.ToneOf(Status);

    public bool CanEdit => _user.CanEdit(AccessArea.StockControl);

    /// <summary>A draft the user may change: one submitted for approval before (docs/adr/0041) is a draft too.</summary>
    public bool IsEditable => CanEdit && Status is AdjustmentStatus.Draft or AdjustmentStatus.Submitted;

    public string? Number => _saved?.Number;

    public string? Reason => _saved?.Reason;

    public string? RaisedText => _saved?.CreatedBy;

    /// <summary>When it was posted, or declined.</summary>
    public string? DecidedText => TimeText.Of(_saved?.PostedAt);

    public string? DecidedBy => _saved?.PostedBy;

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
        Choices.Items.Where(i => i.Id == row.Item?.Id || (IsWastage ? Choices.Places.Any(p => p.ItemId == i.Id) : i.IsActive));

    /// <summary>The line's item's places with stock; the line's own place too, on a posted form.</summary>
    public IEnumerable<StockAtPlace> PlacesFor(StockAdjustmentLineRow row) => row.Item is not { } item
        ? []
        : Choices.Places.Where(p => p.ItemId == item.Id).Concat(row.Place is { } own && !Choices.Places.Contains(own) ? [own] : []);

    /// <summary>The locations another place can be at: those in use, and its own.</summary>
    public IEnumerable<LocationDetail> LocationsFor(StockAdjustmentLineRow row) => Choices.Locations.Where(l => l.IsActive || l.Id == row.Location?.Id);

    /// <summary>A place as the picker shows it: "Warehouse/A1 · 50 kg".</summary>
    public string PlaceText(StockAtPlace place) =>
        $"{place.Place} · {place.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitOf(place.ItemId)}";

    /// <summary>
    /// The lines that take an item below 0 at a place, where the shop allows it: the warning that goes before the question
    /// (StockRules.BelowZeroWarning), empty where nothing does or the shop doesn't allow it, as the server then refuses the
    /// posting anyway (docs/adr/0022). Lines on one item at one place count together.
    /// </summary>
    private string BelowZeroWarning()
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var below = Lines
            .Where(l => l is { IsBlank: false, Place: not null } && l.Change < 0m)
            .GroupBy(l => (l.Place!.ItemId, l.Place!.LocationId, l.Place!.Sublocation.ToUpperInvariant()))
            .Select(g => (Place: g.First().Place!, Taking: -g.Sum(l => l.Change ?? 0m)))
            .Where(p => p.Taking > p.Place.Quantity)
            .Select(p => StockRules.BelowZeroLine(
                Choices.Items.FirstOrDefault(i => i.Id == p.Place.ItemId)?.Name ?? "?", p.Place.Place, p.Place.Quantity, p.Taking, UnitOf(p.Place.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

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
                    l.ItemId, l.LocationId, l.Sublocation, l.Change, l.WastageReason,
                    Choices.Items.FirstOrDefault(i => i.Id == l.ItemId)?.StandardUnitId,
                    detail.Status is AdjustmentStatus.Posted or AdjustmentStatus.Declined ? l.Before : null))]));
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void RaiseSavedChanged()
    {
        foreach (var name in new[] { nameof(Status), nameof(StatusText), nameof(StatusTone), nameof(IsEditable), nameof(Number), nameof(Reason), nameof(RaisedText), nameof(DecidedText), nameof(DecidedBy), nameof(TabTitle) })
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

    // A wastage line has no Location column to name a place by, so one whose place has nothing left now (all of it wasted,
    // say) keeps it; an adjustment's names it by its Location and Shelf, as a new place's line does.
    private StockAdjustmentLineRow RowOf(StockAdjustmentLineSnapshot line)
    {
        var place = PlaceOf(line);
        if (place is null && IsWastage && line is { ItemId: { } itemId, LocationId: { } locationId })
        {
            var location = Choices.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "?";
            place = new StockAtPlace(itemId, locationId, location, line.Sublocation, line.Before ?? 0m);
        }

        var row = new StockAdjustmentLineRow
        {
            Before = line.Before,
            Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
            Place = place,
            Reason = line.Reason,
        };
        if (row.Place is null)
        {
            row.Location = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId);
            row.Sublocation = line.Sublocation;
        }

        row.Change = line.Change;
        row.TypedInUnitId = line.TypedInUnitId;
        return row;
    }

    // The item's place as the choices have it, with what's there, or what was there before a posted line's change; none for
    // a place it has no stock at, which the line names by its location and sublocation.
    private StockAtPlace? PlaceOf(StockAdjustmentLineSnapshot line) =>
        Choices.Places.FirstOrDefault(p => p.ItemId == line.ItemId && p.LocationId == line.LocationId
            && string.Equals(p.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase)) is { } place
            ? place with { Quantity = line.Before ?? place.Quantity }
            : null;

    private StockAdjustmentLineRow Watched(StockAdjustmentLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    public StockAdjustmentFormSnapshot Snapshot() => CaptureSnapshot();

    protected override StockAdjustmentFormSnapshot CaptureSnapshot() =>
        new(EditingId, _adjustedOn, Remarks, [.. Lines.ToSave(static l => l.IsBlank).Select(l => l.ToSnapshot())]);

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
            [.. Lines.ToSave(static l => l.IsBlank).Select(l => l.ToSnapshot()).Select(l => new StockAdjustmentLineDetail(
                l.ItemId ?? 0, l.LocationId ?? 0, l.Sublocation.Trim(), 0m, l.Change ?? 0m, IsWastage ? l.Reason : null,
                l.TypedInUnitId))]),
        SavedVersionToSend, SaveKeyToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady || !IsEditable)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = $"Draft {What} saved.";
    }

    private async Task PostAsync()
    {
        await ShowSavedAsync(await _editor.PostAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} posted. Stock updated.";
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
        KeepNewFormCurrent(SelectedId is null, () => AdjustedOnValue = _view.Today);
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Location = row.Location is { } at ? Choices.Locations.FirstOrDefault(x => x.Id == at.Id) : null;
            if (row.Place is { } place)
            {
                row.Place = PlaceOf(new StockAdjustmentLineSnapshot(place.ItemId, place.LocationId, place.Sublocation, null, null, Before: row.Before))
                    ?? place with { Quantity = row.Before ?? 0m };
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
