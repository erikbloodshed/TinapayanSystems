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

public sealed record CountSheetFormSnapshot(int EditingId, DateOnly CountedOn, DateOnly? CompletedOn, string Remarks, IReadOnlyList<CountSheetLineSnapshot> Lines)
    : IFormSnapshot<CountSheetFormSnapshot>
{
    private static readonly CountSheetLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(CountSheetFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Count Sheets view: one form from its first line to its last count (docs/adr/0064). Its lines are typed into
/// their table, one per item at a place, or brought by Location, each with what's on hand as it's added; the counts are typed
/// while issuing goes on; Complete posts each line's count less its snapshot, with Stock Control's Edit right
/// (docs/adr/0041), and locks it; Reopen unlocks it, and the next Complete posts only what changed (docs/adr/0065). Cancel any
/// time it's open.
/// </summary>
public sealed partial class CountSheetForm : RecordScreenState<CountSheetFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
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
        NewLine = () => Watched(new CountSheetLineRow());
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
        CompleteCommand = new ScreenCommand(
            AskToCompleteAsync,
            () => AreDetailsReady && IsEditable && Lines.Any(l => !l.IsBlank));
        CancelCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(
                BelowZeroWarning([]) + (Posted.Count > 0 ? $"Cancel {Number}? What it posted to stock is reversed." : $"Cancel {Number}? Stock is unchanged."),
                () => StepAsync(_editor.CancelAsync, "cancelled")),
            () => AreDetailsReady && EditingId != 0 && !History.IsDirty && IsEditable);
        ReopenCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(
                Status == CountSheetStatus.Cancelled ? $"Reopen {Number}? It can be counted again." : $"Reopen {Number}? Stock stays as is until the next Complete.",
                () => StepAsync(_editor.ReopenAsync, "reopened")),
            () => AreDetailsReady && !History.IsDirty && CanReopen);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => AsUndoStep(RemoveLine), () => SelectedLine is not null && IsEditable);
        AddByLocationCommand = new ScreenCommand(() => RunSafelyAsync(AddByLocationAsync), () => Location is not null && AreDetailsReady && IsEditable);
    }

    // The day is in the question, and is the one sent: a day typed so the box can't read it counts as blank, which is today.
    private Task AskToCompleteAsync()
    {
        var day = CompletedOn ?? _view.Today;
        return RunWithConfirmationAsync(
            $"{BelowZeroWarning(Lines)}Complete {Number ?? "this count"} on {day.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)}? {(HasPosted ? "Only what changed is" : "Differences are")} posted to stock.",
            () => CompleteAsync(day));
    }

    public StockControlChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand CompleteCommand { get; }

    public ScreenCommand CancelCommand { get; }

    /// <summary>Unlocks a completed or cancelled sheet, with Stock Control's Edit right; no stock moves until the next Complete.</summary>
    public ScreenCommand ReopenCommand { get; }

    public bool CanReopen => _user.CanEdit(AccessArea.StockControl) && EditingId != 0 && StockControlRules.CanReopen(Status);

    // Completed before, so the next Complete posts only what changed.
    private bool HasPosted => _saved?.CompletedAt is not null;

    /// <summary>Never: a count sheet is numbered as it's made, so it's cancelled, not deleted.</summary>
    public ScreenCommand DeleteCommand { get; } = ScreenCommand.Of(() => { }, () => false);

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>Adds a line for each item with stock at <see cref="Location"/>, with what's expected there.</summary>
    public ScreenCommand AddByLocationCommand { get; }

    private LocationDetail? _location;

    /// <summary>The location Add by Location brings, and where a line typed in starts. Not saved: a sheet can count several.</summary>
    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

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

    public CountSheetStatus Status => _saved?.Status ?? CountSheetStatus.InProgress;

    public string StatusText => CountSheetsState.StatusText(Status);

    public FormTone StatusTone => CountSheetsState.ToneOf(Status);

    /// <summary>Neither completed nor cancelled, and the user may change it.</summary>
    public bool IsEditable => _user.CanEdit(AccessArea.StockControl) && Status is CountSheetStatus.Open or CountSheetStatus.InProgress;

    public string? Number => _saved?.Number;

    public string? StartedText => TimeText.Of(_saved?.StartedAt);

    /// <summary>When its differences last went into stock.</summary>
    public string? PostedText => TimeText.Of(_saved?.CompletedAt);

    public string? PostedBy => _saved?.CompletedBy;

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

    private DateOnly? _completedOn;

    /// <summary>The day the count was finished; blank for the day it's completed.</summary>
    public DateOnly? CompletedOn { get => _completedOn; set => RaiseAndSetIfChanged(ref _completedOn, value); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<CountSheetLineRow> Lines { get; } = [];

    public Func<CountSheetLineRow> NewLine { get; }

    private CountSheetLineRow? _selectedLine;

    public CountSheetLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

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
            _takenOff.Clear();
            FormVersion++;
        }

        _saved = detail;
        ApplyRestore(() =>
        {
            EditingId = detail.Id;
            SavedVersion = detail.UpdatedAt;
            foreach (var posted in Posted)
            {
                KeepPlace(PlaceOf(posted.ItemId, posted.LocationId, posted.Sublocation)!);
            }

            Show(new CountSheetFormSnapshot(
                detail.Id, detail.CountedOn, detail.CompletedOn, detail.Remarks ?? string.Empty,
                [.. detail.Lines.Select(l => new CountSheetLineSnapshot(
                    l.ItemId, l.LocationId, l.Sublocation, l.Snapshot, l.UnitId is null ? l.Counted : l.Packs, l.UnitId, l.UomFactor, l.Loose, null))]));
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        if (detail.Status == CountSheetStatus.Open && IsEditable)
        {
            ApplyRestore(AddAnew);
            History.RefreshDirty();
        }

        RaiseSavedChanged();
    }

    // The lines of a sheet left open before docs/adr/0064, when its count hadn't started: as if they were added now, to be saved so.
    private void AddAnew()
    {
        var lines = Lines.ToList();
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(Watched(new CountSheetLineRow { Item = line.Item, Place = line.Place }));
        }
    }

    private void RaiseSavedChanged()
    {
        foreach (var name in new[]
        {
            nameof(Status), nameof(StatusText), nameof(StatusTone), nameof(IsEditable), nameof(Number), nameof(StartedText), nameof(PostedText), nameof(PostedBy), nameof(CanReopen),
            nameof(TabTitle),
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
        _takenOff.Clear();
        FormVersion++;
        _saved = null;
        ApplyRestore(() =>
        {
            EditingId = 0;
            SavedVersion = null;
            SelectedId = null;
            Show(new CountSheetFormSnapshot(0, _view.Today, null, string.Empty, []));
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
        CompletedOn = s.CompletedOn;
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(CountSheetLineRow.Of(line, ItemOf(line.ItemId), PlaceOf(line.ItemId, line.LocationId, line.Sublocation))));
        }

        SelectedLine = null;
    }

    private ReceivingItemChoice? ItemOf(int? itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId);

    // The item at its place as the choices have it; one with no stock left there as the line had it, at 0.
    private StockAtPlace? PlaceOf(int? itemId, int? locationId, string sublocation) => (itemId, locationId) is not ({ } item, { } location)
        ? null
        : Choices.Places.FirstOrDefault(p => p.ItemId == item && p.LocationId == location && string.Equals(p.Sublocation, sublocation, StringComparison.OrdinalIgnoreCase))
            ?? new StockAtPlace(item, location, Choices.Locations.FirstOrDefault(l => l.Id == location)?.Name ?? "its place", sublocation, 0m);

    private CountSheetLineRow Watched(CountSheetLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    public CountSheetFormSnapshot Snapshot() => CaptureSnapshot();

    protected override CountSheetFormSnapshot CaptureSnapshot() => new(EditingId, _countedOn, CompletedOn, Remarks, [.. Lines.ToSave(static l => l.IsBlank).Select(l => l.ToSnapshot())]);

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
            [.. Lines.ToSave(static l => l.IsBlank).Select(l => new CountSheetLineDetail(
                l.Item?.Id ?? 0, l.Place?.LocationId ?? 0, l.Place?.Sublocation ?? string.Empty, l.Snapshot, l.Counted,
                l.UnitId, l.UomFactor, l.UnitId is null ? null : l.Typed, l.Loose, l.TypedInUnitId))],
            CompletedOn),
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

    private async Task CompleteAsync(DateOnly day)
    {
        var (request, wasPosted) = (Request(), HasPosted);
        await ShowSavedAsync(await _editor.CompleteAsync(request with { Sheet = request.Sheet with { CompletedOn = day } }, CancellationToken.None));
        SuccessMessage = $"{Number} completed. {(wasPosted ? "Changes" : "Differences")} posted.";
    }

    private async Task StepAsync(Func<CountSheetStep, CancellationToken, Task> take, string done)
    {
        await take(new CountSheetStep(EditingId, SavedVersionToSend), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} is {done}.";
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
        TakeStock();
        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
    }

    /// <summary>The location, and the lines' items and places, as the view has just read them; what each line expects stays.</summary>
    internal void TakeStock()
    {
        Location = Location is { } at ? Choices.Locations.FirstOrDefault(x => x.Id == at.Id) : null;
        foreach (var row in Lines)
        {
            row.Reread(ItemOf(row.Item?.Id), PlaceOf(row.Place?.ItemId, row.Place?.LocationId, row.Place?.Sublocation ?? string.Empty));
        }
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

    /// <summary>Its status in words: "Counting", "Completed", "Cancelled".</summary>
    public static string StatusText(CountSheetStatus status) => status is CountSheetStatus.Open or CountSheetStatus.InProgress ? "Counting" : status.ToString();

    /// <summary>What it comes to, for its badge.</summary>
    public static FormTone ToneOf(CountSheetStatus status) => status switch
    {
        CountSheetStatus.Open or CountSheetStatus.InProgress => FormTone.Open,
        CountSheetStatus.Completed => FormTone.Done,
        _ => FormTone.Cancelled,
    };

    private static FormListEntry EntryOf(CountSheetSummary s) => new(s.Id, s.Number, StatusText(s.Status), ToneOf(s.Status), (int)s.Status, s.CountedOn, s.Remarks);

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

    /// <summary>Reads the choices again, for what's on hand now; a failure is the caller's to show.</summary>
    internal async Task ReadStockAsync()
    {
        var choices = await _choices.GetChoicesAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        RefreshingEach(forms, () =>
        {
            Choices = choices;
            forms.ForEach(form => form.TakeStock());
        });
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
