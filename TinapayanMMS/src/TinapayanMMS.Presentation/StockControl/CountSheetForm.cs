using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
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

/// <summary>A count sheet's line: an item at a place (docs/adr/0049), what was there when the count started, and what was counted.</summary>
public sealed class CountSheetLineRow : ObservableRow
{
    public required ReceivingItemChoice? Item { get; init; }

    public required StockAtPlace Place { get; init; }

    /// <summary>On hand when the count started; none while the sheet is open.</summary>
    public decimal? Snapshot { get; init; }

    /// <summary>The unit it's counted in, as the count started (docs/adr/0060); null for the standard unit, or while the sheet is open.</summary>
    public int? UnitId { get; init; }

    /// <summary>Standard units in one of <see cref="UnitId"/>; null with none.</summary>
    public decimal? UomFactor { get; init; }

    private decimal? _typed;

    /// <summary>What's typed in Counted: how many of the unit it's counted in.</summary>
    public decimal? Typed { get => _typed; set => Count(ref _typed, value); }

    private decimal? _loose;

    /// <summary>What was in opened packs, in the standard unit; for a line counted in another alone.</summary>
    public decimal? Loose { get => _loose; set => Count(ref _loose, value); }

    /// <summary>What was counted, in the standard unit; null with nothing typed.</summary>
    public decimal? Counted => UomFactor is { } factor ? StockControlRules.CountedOf(Typed, Loose, factor) : Typed;

    private void Count(ref decimal? field, decimal? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (RaiseAndSetIfChanged(ref field, value, name))
        {
            RaisePropertyChanged(nameof(Counted));
            RaisePropertyChanged(nameof(Difference));
        }
    }

    /// <summary>What was counted less the snapshot: what completing the count posts.</summary>
    public decimal? Difference => Counted is { } counted && Snapshot is { } snapshot ? counted - snapshot : null;

    public CountSheetLineSnapshot ToSnapshot() => new(Item?.Id ?? Place.ItemId, Place.LocationId, Place.Sublocation, Snapshot, Typed, UnitId, UomFactor, Loose);
}

public sealed record CountSheetLineSnapshot(
    int ItemId, int LocationId, string Sublocation, decimal? Snapshot, decimal? Typed, int? UnitId, decimal? UomFactor, decimal? Loose);

public sealed record CountSheetFormSnapshot(int EditingId, DateOnly CountedOn, string Remarks, IReadOnlyList<CountSheetLineSnapshot> Lines)
    : IFormSnapshot<CountSheetFormSnapshot>
{
    private static readonly CountSheetLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(CountSheetFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Count Sheets view, TinapayanHub's count: while it's open, lines are added by item or by location, one per
/// item at a place; Start takes the snapshot of what's on hand; the counts are typed while issuing goes on; Complete posts
/// each line's count less its snapshot, with Stock Control's Edit right (docs/adr/0041). Cancel any time before.
/// </summary>
public sealed class CountSheetForm : RecordScreenState<CountSheetFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    public const string StartQuestion = "Start the count? Expected quantities are set from stock, and no more lines can be added.";

    private readonly CountSheetsState _view;
    private readonly ICountSheetQueries _queries;
    private readonly ICountSheetEditor _editor;
    private readonly CurrentUserState _user;
    private readonly BehaviorSubject<CountSheetSummary?> _picks = new(null);
    private CountSheetDetail? _saved;

    internal CountSheetForm(CountSheetsState view, ICountSheetQueries queries, ICountSheetEditor editor, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        _user = user;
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
        StartCommand = new ScreenCommand(() => RunWithConfirmationAsync(StartQuestion, StartAsync), () => AreDetailsReady && IsOpen && CanEdit && Lines.Count > 0);
        CompleteCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(BelowZeroWarning() + CompleteQuestion, CompleteAsync),
            () => AreDetailsReady && Status == CountSheetStatus.InProgress && CanComplete);
        CancelCommand = new ScreenCommand(
            () => RunWithConfirmationAsync($"Cancel {Number}? Stock is unchanged.", CancelAsync),
            () => AreDetailsReady && EditingId != 0 && !History.IsDirty && IsEditable);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && IsOpen && CanEdit);
        AddByItemCommand = ScreenCommand.Of(() => AddPlaces(p => p.ItemId == AddItem?.Id), () => AddItem is not null && IsOpen && CanEdit);
        AddByLocationCommand = ScreenCommand.Of(() => AddPlaces(p => p.LocationId == AddLocation?.Id), () => AddLocation is not null && IsOpen && CanEdit);
    }

    private string CompleteQuestion => $"Complete {Number}? Differences are posted to stock. This can't be undone.";

    public StockControlChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand StartCommand { get; }

    public ScreenCommand CompleteCommand { get; }

    public ScreenCommand CancelCommand { get; }

    /// <summary>Never: a count sheet is numbered as it's made, so it's cancelled, not deleted.</summary>
    public ScreenCommand DeleteCommand { get; } = ScreenCommand.Of(() => { }, () => false);

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>Adds a line for each place <see cref="AddItem"/> has stock at.</summary>
    public ScreenCommand AddByItemCommand { get; }

    /// <summary>Adds a line for each item with stock at <see cref="AddLocation"/>.</summary>
    public ScreenCommand AddByLocationCommand { get; }

    private ReceivingItemChoice? _addItem;

    /// <summary>The item Add by Item adds. Not saved.</summary>
    public ReceivingItemChoice? AddItem { get => _addItem; set => RaiseAndSetIfChanged(ref _addItem, value); }

    private LocationDetail? _addLocation;

    /// <summary>The location Add by Location adds. Not saved.</summary>
    public LocationDetail? AddLocation { get => _addLocation; set => RaiseAndSetIfChanged(ref _addLocation, value); }

    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? "New count sheet";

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

    public CountSheetStatus Status => _saved?.Status ?? CountSheetStatus.Open;

    public string StatusText => CountSheetsState.StatusText(Status);

    public bool IsOpen => Status == CountSheetStatus.Open;

    /// <summary>Started: each line shows what was expected, and its count can be typed.</summary>
    public bool IsCounting => Status != CountSheetStatus.Open;

    public bool CanEdit => _user.CanEdit(AccessArea.StockControl);

    public bool CanComplete => CanEdit;

    /// <summary>Open or counting, and the user may change it.</summary>
    public bool IsEditable => CanEdit && Status is CountSheetStatus.Open or CountSheetStatus.InProgress;

    public bool CanTypeCounts => IsEditable && Status == CountSheetStatus.InProgress;

    public string? Number => _saved?.Number;

    public string? StartedText => _saved?.StartedAt is { } at ? at.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture) : null;

    public string? CompletedText => _saved is { CompletedAt: { } at, CompletedBy: var by }
        ? $"{at.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture)} by {by}"
        : null;

    private DateOnly _countedOn;

    public DateOnly? CountedOnValue
    {
        get => _countedOn;
        set
        {
            if (value is { } day && day != _countedOn)
            {
                _countedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<CountSheetLineRow> Lines { get; } = [];

    private CountSheetLineRow? _selectedLine;

    public CountSheetLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    /// <summary>
    /// The lines whose count takes an item below 0 at its place, where the shop allows it: the warning that goes before the
    /// question (StockRules.BelowZeroWarning), empty where nothing does or the shop doesn't allow it, as the server then
    /// refuses the completion anyway (docs/adr/0022). A count takes out the difference from what was expected when the
    /// sheet was made, so it goes below 0 only where stock left the place while the count was going on: the sheet's
    /// figures are stale, and the warning says so by naming what's on hand now.
    /// </summary>
    private string BelowZeroWarning()
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var below = Lines
            .Where(l => l.Difference < 0m && l.Place.Quantity + l.Difference < 0m)
            .Select(l => StockRules.BelowZeroLine(
                Choices.Items.FirstOrDefault(i => i.Id == l.Place.ItemId)?.Name ?? "?", l.Place.Place, l.Place.Quantity, -(l.Difference ?? 0m),
                UnitOf(l.Place.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    /// <summary>The items Add by Item picks: those with stock.</summary>
    public IEnumerable<ReceivingItemChoice> ItemsWithStock => Choices.Items.Where(i => Choices.Places.Any(p => p.ItemId == i.Id && p.HoldsStock));

    /// <summary>The standard unit of an item, as its stock is kept in.</summary>
    public string UnitOf(int? itemId) => NameOf(ItemOf(itemId)?.StandardUnitId);

    /// <summary>The unit a line's Counted is in: its item's counting unit as the count started (as it is now, while it's open), else the standard one.</summary>
    public string CountingUnitOf(CountSheetLineRow line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return CountedByPack(line) is { } pack ? NameOf(pack.UnitId) : UnitOf(line.Place.ItemId);
    }

    /// <summary>The same with what one is: "sack (= 25 kg)".</summary>
    public string CountingUnitTextOf(CountSheetLineRow line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var standard = UnitOf(line.Place.ItemId);
        return CountedByPack(line) is { } pack ? UnitConversionRules.Describe(NameOf(pack.UnitId), pack.Factor, standard) : standard;
    }

    /// <summary>Whether a line is counted in a unit other than the standard one, so it has a Loose (docs/adr/0060).</summary>
    public bool HasLoose(CountSheetLineRow line) => CountedByPack(line) is not null;

    /// <summary>Whether any line is: the sheet then shows Loose, and what each line comes to.</summary>
    public bool HasLooseLines => Lines.Any(HasLoose);

    private (int UnitId, decimal Factor)? CountedByPack(CountSheetLineRow line) => IsOpen
        ? ItemOf(line.Place.ItemId) is { CountingUnitId: { } counting, CountingFactor: { } worth } ? (counting, worth) : null
        : line is { UnitId: { } unit, UomFactor: { } factor } ? (unit, factor) : null;

    private ReceivingItemChoice? ItemOf(int? itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId);

    private string NameOf(int? unitId) => Choices.Units.FirstOrDefault(u => u.Id == unitId)?.Abbreviation ?? string.Empty;

    /// <summary>A place as a line names it: "Warehouse/A1".</summary>
    public static string PlaceOf(StockAtPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return place.Place;
    }

    // Adds a line for each item at a place with stock the filter keeps, skipping those already on the sheet.
    private void AddPlaces(Func<StockAtPlace, bool> keep)
    {
        var there = Lines.Select(l => (l.Place.ItemId, l.Place.LocationId, l.Place.Sublocation.ToUpperInvariant())).ToHashSet();
        foreach (var place in Choices.Places.Where(p => p.HoldsStock).Where(keep).Where(p => !there.Contains((p.ItemId, p.LocationId, p.Sublocation.ToUpperInvariant())))
            .OrderBy(p => Choices.Items.FirstOrDefault(i => i.Id == p.ItemId)?.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Location).ThenBy(p => p.Sublocation))
        {
            Lines.Add(Watched(new CountSheetLineRow { Item = Choices.Items.FirstOrDefault(i => i.Id == place.ItemId), Place = place }));
        }
    }

    public void Pick(CountSheetSummary found)
    {
        if (found.Id != SelectedId || EditingId != found.Id)
        {
            SelectedId = found.Id;
            AreDetailsReady = false;
            _picks.OnNext(found);
        }
    }

    private async Task LoadDetailsAsync(CountSheetSummary? found, CancellationToken cancellationToken)
    {
        if (found is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(found.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(CountSheetDetail detail)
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
            Show(new CountSheetFormSnapshot(
                detail.Id, detail.CountedOn, detail.Remarks ?? string.Empty,
                [.. detail.Lines.Select(l => new CountSheetLineSnapshot(
                    l.ItemId, l.LocationId, l.Sublocation, l.Snapshot, l.UnitId is null ? l.Counted : l.Packs, l.UnitId, l.UomFactor, l.Loose))]));
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void RaiseSavedChanged()
    {
        foreach (var name in new[]
        {
            nameof(Status), nameof(StatusText), nameof(IsOpen), nameof(IsCounting), nameof(IsEditable), nameof(CanTypeCounts), nameof(Number), nameof(StartedText),
            nameof(CompletedText), nameof(TabTitle),
        })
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
            Show(new CountSheetFormSnapshot(0, _view.Today, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void Show(CountSheetFormSnapshot s)
    {
        EditingId = s.EditingId;
        _countedOn = s.CountedOn;
        RaisePropertyChanged(nameof(CountedOnValue));
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(new CountSheetLineRow
            {
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId), Place = StockOf(line), Snapshot = line.Snapshot,
                UnitId = line.UnitId, UomFactor = line.UomFactor, Typed = line.Typed, Loose = line.Loose,
            }));
        }

        SelectedLine = null;
    }

    // The item at its place as the choices have it; one with no stock left there as the line had it.
    private StockAtPlace StockOf(CountSheetLineSnapshot line) =>
        Choices.Places.FirstOrDefault(p => p.ItemId == line.ItemId && p.LocationId == line.LocationId && string.Equals(p.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))
            ?? new StockAtPlace(
                line.ItemId, line.LocationId, Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "its place", line.Sublocation, 0m);

    private CountSheetLineRow Watched(CountSheetLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    public CountSheetFormSnapshot Snapshot() => CaptureSnapshot();

    protected override CountSheetFormSnapshot CaptureSnapshot() => new(EditingId, _countedOn, Remarks, [.. Lines.Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(CountSheetFormSnapshot snapshot, CountSheetFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && IsEditable;

    protected override string UnsavedChangesName => _saved?.Number ?? "the new count sheet";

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

    private CountSheetSaveRequest Request() => new(
        new CountSheetDetail(
            EditingId, null, Status, _countedOn, Remarks.Trim(), null, null, null, null, null,
            [.. Lines.Select(l => new CountSheetLineDetail(
                l.Place.ItemId, l.Place.LocationId, l.Place.Sublocation, null, l.Counted, l.UnitId, l.UomFactor, l.UnitId is null ? null : l.Typed, l.Loose))]),
        SavedVersionToSend, SaveKeyToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady || !IsEditable)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} is saved.";
    }

    private async Task StartAsync()
    {
        await ShowSavedAsync(await _editor.StartAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} started.";
    }

    private async Task CompleteAsync()
    {
        await ShowSavedAsync(await _editor.CompleteAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} completed. Differences posted.";
    }

    private async Task CancelAsync()
    {
        await _editor.CancelAsync(new CountSheetStep(EditingId, SavedVersionToSend), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} is cancelled.";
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
        KeepNewFormCurrent(SelectedId is null, () => CountedOnValue = _view.Today);
        AddItem = AddItem is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
        AddLocation = AddLocation is { } at ? Choices.Locations.FirstOrDefault(x => x.Id == at.Id) : null;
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

/// <summary>The Count Sheets view: the sheets in a table beside a tab for each one open.</summary>
public sealed class CountSheetsState : RecordViewState<CountSheetForm>, IFormsListHost
{
    private readonly ICountSheetQueries _queries;
    private readonly ICountSheetEditor _editor;
    private readonly IStockControlQueries _choices;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public CountSheetsState(CountSheetServices services, CurrentUserState user, IViewStateStore viewStateStore, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        _queries = services.Queries;
        _editor = services.Editor;
        _choices = services.Choices;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, viewStateStore, "CountSheets", "New count sheet");
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => AfterUnsavedChangesAsync(() => List.NewInList()));
        OpenBlank();
    }

    public FormsList List { get; }

    public IReadOnlyList<CountSheetSummary> Summaries { get; private set; } = [];

    public StockControlChoices Choices { get; private set; } = StockControlChoices.Empty;

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override Action<CountSheetForm> StartBlank => static form => form.StartNew();

    protected override CountSheetForm NewForm() => new(this, _queries, _editor, _user, _logger);

    /// <summary>Its status in words: "Open", "Counting", "Completed", "Cancelled".</summary>
    public static string StatusText(CountSheetStatus status) => status == CountSheetStatus.InProgress ? "Counting" : status.ToString();

    private static FormListEntry EntryOf(CountSheetSummary s) => new(s.Id, s.Number, StatusText(s.Status), (int)s.Status, s.CountedOn, s.Remarks);

    private async Task LoadAsync()
    {
        var (choices, summaries) = await BothAsync(_choices.GetChoicesAsync(CancellationToken.None), _queries.ListAsync(CancellationToken.None));
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Choices = choices;
                Summaries = summaries;
                Entries = [.. summaries.Select(EntryOf)];
                RaisePropertyChanged(nameof(Summaries));
                List.RefreshTree();
            });
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }
        });
        foreach (var (form, load) in loads)
        {
            await form.EndLoadAsync(load);
        }

        OpenRecordWaiting();
    }

    private void OpenFromList(int id, bool keep = false)
    {
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } found)
        {
            OpenInTab(id, keep, form => form.Pick(found));
        }
    }

    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (Summaries.All(r => r.Id != id))
        {
            RecordToOpen = id;
            return;
        }

        // One open already keeps the list as it's searched: going back to its tab isn't looking for it.
        if (List.Find(id) is null && Tabs.Holding(id) is null)
        {
            List.SearchText = string.Empty;
        }

        OpenFromList(id);
    }

    public override bool OpenByName(string text)
    {
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } found)
        {
            return false;
        }

        OpenRecord(found.Id);
        return true;
    }

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => Task.CompletedTask;
}

/// <summary>The count sheets' use cases, with Stock Control's choices: what their view reads and writes through.</summary>
public sealed record CountSheetServices(ICountSheetQueries Queries, ICountSheetEditor Editor, IStockControlQueries Choices);
