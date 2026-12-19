using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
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

/// <summary>A count sheet's line: a lot of an item at its place, what was there when the count started, and what was counted.</summary>
public sealed class CountSheetLineRow : ObservableRow
{
    public required ReceivingItemChoice? Item { get; init; }

    public required LotAtPlace Lot { get; init; }

    /// <summary>On hand when the count started; none while the sheet is open.</summary>
    public decimal? Snapshot { get; init; }

    private decimal? _counted;

    public decimal? Counted
    {
        get => _counted;
        set
        {
            if (RaiseAndSetIfChanged(ref _counted, value))
            {
                RaisePropertyChanged(nameof(Difference));
            }
        }
    }

    /// <summary>What was counted less the snapshot: what completing the count posts.</summary>
    public decimal? Difference => Counted is { } counted && Snapshot is { } snapshot ? counted - snapshot : null;

    public CountSheetLineSnapshot ToSnapshot() => new(Item?.Id ?? Lot.ItemId, Lot.LotId, Lot.LotNumber, Lot.ExpiryDate, Lot.LocationId, Lot.Sublocation, Snapshot, Counted);
}

public sealed record CountSheetLineSnapshot(
    int ItemId, int LotId, string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation, decimal? Snapshot, decimal? Counted);

public sealed record CountSheetFormSnapshot(int EditingId, DateOnly CountedOn, string Remarks, IReadOnlyList<CountSheetLineSnapshot> Lines)
    : IFormSnapshot<CountSheetFormSnapshot>
{
    private static readonly CountSheetLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(CountSheetFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Count Sheets view, TinapayanHub's count: while it's open, lines are added by item or by location, one per
/// lot at its place; Start takes the snapshot of what's on hand; the counts are typed while issuing goes on; Complete posts
/// each line's count less its snapshot, with Stock Control's Edit right (docs/adr/0041). Cancel any time before.
/// </summary>
public sealed class CountSheetForm : RecordScreenState<CountSheetFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    public const string StartQuestion = "Start the count? What's on hand now becomes each line's expected quantity, and lines can't be added after.";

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
            () => RunWithConfirmationAsync($"Cancel {Number}? Nothing it counted goes into stock.", CancelAsync),
            () => AreDetailsReady && EditingId != 0 && !History.IsDirty && IsEditable);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && IsOpen && CanEdit);
        AddByItemCommand = ScreenCommand.Of(() => AddLots(l => l.ItemId == AddItem?.Id), () => AddItem is not null && IsOpen && CanEdit);
        AddByLocationCommand = ScreenCommand.Of(() => AddLots(l => l.LocationId == AddLocation?.Id), () => AddLocation is not null && IsOpen && CanEdit);
    }

    private string CompleteQuestion => $"Complete {Number}? Each counted line's difference from what was expected goes into or out of stock, and it can't be changed after.";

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

    /// <summary>Adds a line for each lot of <see cref="AddItem"/> with stock, at each place it's at.</summary>
    public ScreenCommand AddByItemCommand { get; }

    /// <summary>Adds a line for each lot with stock at <see cref="AddLocation"/>.</summary>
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

    public string StatusText => Status == CountSheetStatus.InProgress ? "Counting" : Status.ToString();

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

    /// <summary>The items Add by Item picks: those with stock.</summary>
    /// <summary>
    /// The lines whose count takes a lot below 0 at its place, where the shop allows it: the warning that goes before the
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
            .Where(l => l.Difference < 0m && l.Lot.Quantity + l.Difference < 0m)
            .Select(l => StockRules.BelowZeroLine(
                Choices.Items.FirstOrDefault(i => i.Id == l.Lot.ItemId)?.Name ?? "?", l.Lot.LotNumber, PlaceOf(l.Lot), l.Lot.Quantity, -(l.Difference ?? 0m),
                UnitOf(l.Lot.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    public IEnumerable<ReceivingItemChoice> ItemsWithStock => Choices.Items.Where(i => Choices.Lots.Any(l => l.ItemId == i.Id && l.HoldsStock));

    /// <summary>The standard unit of an item, as the counts are typed in.</summary>
    public string UnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    /// <summary>A lot's place: "Warehouse/A1".</summary>
    public static string PlaceOf(LotAtPlace lot) => lot.Sublocation.Length == 0 ? lot.Location : $"{lot.Location}/{lot.Sublocation}";

    // Adds a line for each lot with stock the filter keeps, skipping those already on the sheet.
    private void AddLots(Func<LotAtPlace, bool> keep)
    {
        var there = Lines.Select(l => l.Lot).ToHashSet();
        foreach (var lot in Choices.Lots.Where(l => l.HoldsStock).Where(keep).Where(l => !there.Contains(l))
            .OrderBy(l => Choices.Items.FirstOrDefault(i => i.Id == l.ItemId)?.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Location).ThenBy(l => l.Sublocation))
        {
            Lines.Add(Watched(new CountSheetLineRow { Item = Choices.Items.FirstOrDefault(i => i.Id == lot.ItemId), Lot = lot }));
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
                [.. detail.Lines.Select(l => new CountSheetLineSnapshot(l.ItemId, l.LotId, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Snapshot, l.Counted))]));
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
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId), Lot = LotOf(line), Snapshot = line.Snapshot, Counted = line.Counted,
            }));
        }

        SelectedLine = null;
    }

    // The lot at its place as the choices have it; one with no stock left there as the line had it.
    private LotAtPlace LotOf(CountSheetLineSnapshot line) =>
        Choices.Lots.FirstOrDefault(l => l.LotId == line.LotId && l.LocationId == line.LocationId && string.Equals(l.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))
            ?? new LotAtPlace(
                line.ItemId, line.LotId, line.LotNumber, line.ExpiryDate, _countedOn, line.LocationId,
                Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "its place", line.Sublocation, 0m);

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
            [.. Lines.Select(l => new CountSheetLineDetail(l.Lot.ItemId, l.Lot.LotId, l.Lot.LocationId, l.Lot.Sublocation, null, l.Counted))]),
        SavedVersionToSend);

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
        SuccessMessage = $"{Number} is started: type what's counted on each line.";
    }

    private async Task CompleteAsync()
    {
        await ShowSavedAsync(await _editor.CompleteAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} is completed: its differences are posted.";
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

/// <summary>The Count Sheets view: the sheets in a list by step (Open, Counting, Done) beside a tab for each one open.</summary>
public sealed class CountSheetsState : RecordViewState<CountSheetForm>, IFormsListHost
{
    public const string OpenFolder = "Open";
    public const string CountingFolder = "Counting";
    public const string DoneFolder = "Done";

    private readonly ICountSheetQueries _queries;
    private readonly ICountSheetEditor _editor;
    private readonly IStockControlQueries _choices;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public CountSheetsState(ICountSheetQueries queries, ICountSheetEditor editor, IStockControlQueries choices, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _choices = choices;
        _user = user;
        _clock = clock;
        _logger = logger;
        var folders = new[] { OpenFolder, CountingFolder, DoneFolder };
        List = new FormsList(this, new FormTree(folders, new HashSet<string>(folders)), "New count sheet", OpenFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public IReadOnlyList<CountSheetSummary> Summaries { get; private set; } = [];

    public StockControlChoices Choices { get; private set; } = StockControlChoices.Empty;

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override CountSheetForm NewForm() => new(this, _queries, _editor, _user, _logger);

    private static FormListEntry EntryOf(CountSheetSummary s) => new(
        s.Id,
        s.Number,
        s.Remarks is { Length: > 0 } remarks
            ? $"{s.CountedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {remarks}"
            : $"{s.CountedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)}{(s.Status == CountSheetStatus.Cancelled ? " · cancelled" : string.Empty)}",
        s.Status switch
        {
            CountSheetStatus.Open => OpenFolder,
            CountSheetStatus.InProgress => CountingFolder,
            _ => DoneFolder,
        },
        $"{s.CountedOn:yyyy-MM-dd}/{s.Number}/{s.Id:D9}",
        s.UpdatedAt,
        false);

    private async Task LoadAsync()
    {
        var choices = await _choices.GetChoicesAsync(CancellationToken.None);
        var summaries = await _queries.ListAsync(CancellationToken.None);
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

        if (List.VisibleEntries.All(e => e.Id != id))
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

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => Task.CompletedTask;
}
