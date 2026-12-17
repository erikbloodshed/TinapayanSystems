using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Returns;

/// <summary>A return's line, typed straight into its table: one of the department's release lines, and how much of it comes back.</summary>
public sealed class StoresReturnLineRow : ObservableRow
{
    private ReturnableLine? _released;

    /// <summary>The release line it comes back from: its item, lot and place.</summary>
    public ReturnableLine? Released
    {
        get => _released;
        set
        {
            var was = _released?.ReleaseLineId;
            if (RaiseAndSetIfChanged(ref _released, value) && was != value?.ReleaseLineId)
            {
                TypedInUnitId = UnitOfItem();
            }
        }
    }

    private decimal? _quantity;

    public decimal? Quantity
    {
        get => _quantity;
        set
        {
            if (RaiseAndSetIfChanged(ref _quantity, value))
            {
                TypedInUnitId = UnitOfItem();
            }
        }
    }

    /// <summary>
    /// Its item's standard unit as its quantity was typed (docs/adr/0044): the item read again in another, the save refuses
    /// the line until it's typed again.
    /// </summary>
    public int? TypedInUnitId { get; set; }

    /// <summary>An item's standard unit as the form's choices have it, given as the form watches the row.</summary>
    internal Func<int, int?>? StandardUnitOf { get; set; }

    private int? UnitOfItem() => Released is { } released ? StandardUnitOf?.Invoke(released.ItemId) : null;

    public bool IsBlank => Released is null && Quantity is null;

    public StoresReturnLineSnapshot ToSnapshot() => new(Released?.ReleaseLineId, Quantity, TypedInUnitId);
}

public sealed record StoresReturnLineSnapshot(int? ReleaseLineId, decimal? Quantity, int? TypedInUnitId = null);

public sealed record StoresReturnFormSnapshot(int EditingId, DateOnly ReturnedOn, int? DepartmentId, string Remarks, IReadOnlyList<StoresReturnLineSnapshot> Lines)
    : IFormSnapshot<StoresReturnFormSnapshot>
{
    private static readonly StoresReturnLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(StoresReturnFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Returns view: a return to stores' form with its own undo: the department the materials went to, then its
/// lines typed straight into a table, each one of that department's release lines and how much of it comes back. Save keeps
/// a draft; Post numbers it (RTS) and brings its lines back into stock, to the lot and place they left; it only shows after
/// (docs/adr/0024).
/// </summary>
public sealed class StoresReturnForm : RecordScreenState<StoresReturnFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    public const string PostQuestion = "Post this return? Its lines come back into stock, and it can't be changed after.";

    private readonly StoresReturnsState _view;
    private readonly IStoresReturnQueries _queries;
    private readonly IStoresReturnEditor _editor;
    private readonly BehaviorSubject<StoresReturnSummary?> _picks = new(null);
    private StoresReturnDetail? _saved;

    internal StoresReturnForm(StoresReturnsState view, IStoresReturnQueries queries, IStoresReturnEditor editor, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        NewLine = () => Watched(new StoresReturnLineRow());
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
        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty && AreDetailsReady && !IsPosted);
        PostCommand = new ScreenCommand(() => RunWithConfirmationAsync(PostQuestion, PostAsync), () => AreDetailsReady && !IsPosted);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && !IsPosted);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && !IsPosted);
    }

    public StoresReturnChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand PostCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? (EditingId == 0 ? "New return" : "Draft return");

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

    public bool IsPosted => _saved?.Status == ReceiptStatus.Posted;

    public string? Number => _saved?.Number;

    public string? PostedText => _saved is { PostedAt: { } at, PostedBy: var by }
        ? $"{at.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture)} by {by}"
        : null;

    private DateOnly _returnedOn;

    public DateOnly? ReturnedOnValue
    {
        get => _returnedOn;
        set
        {
            if (value is { } day && day != _returnedOn)
            {
                _returnedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private DepartmentDetail? _department;

    /// <summary>The department the materials were released to: its release lines are what the lines pick from.</summary>
    public DepartmentDetail? Department
    {
        get => _department;
        set
        {
            if (RaiseAndSetIfChanged(ref _department, value) && !IsBusyApplying)
            {
                // Another department's lines don't come back on this one.
                foreach (var row in Lines.Where(l => l.Released is { } r && r.DepartmentId != value?.Id).ToList())
                {
                    Lines.Remove(row);
                }
            }
        }
    }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    /// <summary>The departments with something released and still out, and the return's own, by name.</summary>
    public IEnumerable<DepartmentDetail> Departments =>
        Choices.Lines.Where(l => l.StillOut > 0m || l.DepartmentId == Department?.Id)
            .Select(l => new DepartmentDetail(l.DepartmentId, l.Department, true)).Distinct().OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase);

    // The department a release line went to, as the picker lists it: the return's own may have nothing still out.
    private DepartmentDetail? DepartmentOf(int? id) =>
        Choices.Lines.FirstOrDefault(l => l.DepartmentId == id) is { } line ? new DepartmentDetail(line.DepartmentId, line.Department, true) : null;

    public ObservableCollection<StoresReturnLineRow> Lines { get; } = [];

    public Func<StoresReturnLineRow> NewLine { get; }

    private StoresReturnLineRow? _selectedLine;

    public StoresReturnLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    /// <summary>The department's release lines with something still out; the line's own too.</summary>
    public IEnumerable<ReturnableLine> ReleasedFor(StoresReturnLineRow row) => Choices.Lines.Where(l =>
        l == row.Released || (l.DepartmentId == Department?.Id && l.StillOut > 0m));

    /// <summary>A release line as the picker shows it: "MIS-2026-0001 · Flour · L1 · Warehouse/A1 · 30 kg out".</summary>
    public string ReleasedText(ReturnableLine line) => string.Join(
        " · ",
        line.ReleaseNumber,
        Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?",
        line.LotNumber,
        line.Sublocation.Length == 0 ? line.Location : $"{line.Location}/{line.Sublocation}",
        $"{line.StillOut.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitOf(line.ItemId)} out");

    /// <summary>The standard unit of an item, as the lines' quantities are typed in.</summary>
    public string UnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    public void Pick(StoresReturnSummary found)
    {
        if (found.Id != SelectedId || EditingId != found.Id)
        {
            SelectedId = found.Id;
            AreDetailsReady = false;
            _picks.OnNext(found);
        }
    }

    private async Task LoadDetailsAsync(StoresReturnSummary? found, CancellationToken cancellationToken)
    {
        if (found is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(found.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(StoresReturnDetail detail)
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
            Show(new StoresReturnFormSnapshot(
                detail.Id, detail.ReturnedOn, detail.DepartmentId, detail.Remarks ?? string.Empty,
                [.. detail.Lines.Select(l => new StoresReturnLineSnapshot(l.ReleaseLineId, l.Quantity, StandardUnitOf(ItemOfRelease(l.ReleaseLineId))))]));
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void RaiseSavedChanged()
    {
        RaisePropertyChanged(nameof(IsPosted));
        RaisePropertyChanged(nameof(Number));
        RaisePropertyChanged(nameof(PostedText));
        RaisePropertyChanged(nameof(TabTitle));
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
            Show(new StoresReturnFormSnapshot(0, _view.Today, null, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void Show(StoresReturnFormSnapshot s)
    {
        EditingId = s.EditingId;
        _returnedOn = s.ReturnedOn;
        RaisePropertyChanged(nameof(ReturnedOnValue));
        Department = DepartmentOf(s.DepartmentId);
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(new StoresReturnLineRow
            {
                Released = Choices.Lines.FirstOrDefault(l => l.ReleaseLineId == line.ReleaseLineId),
                Quantity = line.Quantity,
                TypedInUnitId = line.TypedInUnitId,
            }));
        }

        SelectedLine = null;
    }

    private StoresReturnLineRow Watched(StoresReturnLineRow row)
    {
        row.StandardUnitOf = id => StandardUnitOf(id);
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    private int? StandardUnitOf(int? itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId)?.StandardUnitId;

    private int? ItemOfRelease(int releaseLineId) => Choices.Lines.FirstOrDefault(l => l.ReleaseLineId == releaseLineId)?.ItemId;

    public StoresReturnFormSnapshot Snapshot() => CaptureSnapshot();

    protected override StoresReturnFormSnapshot CaptureSnapshot() =>
        new(EditingId, _returnedOn, Department?.Id, Remarks, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(StoresReturnFormSnapshot snapshot, StoresReturnFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && !IsPosted;

    protected override string UnsavedChangesName => _saved?.Number ?? "the new return";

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

    private StoresReturnSaveRequest Request() => new(
        new StoresReturnDetail(
            EditingId, null, ReceiptStatus.Draft, _returnedOn, Department?.Id ?? 0, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), null, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => new StoresReturnLineDetail(l.Released?.ReleaseLineId ?? 0, l.Quantity ?? 0m, l.TypedInUnitId))]),
        SavedVersionToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady || IsPosted)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = "The draft return is saved.";
    }

    private async Task PostAsync()
    {
        await ShowSavedAsync(await _editor.PostAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} is posted.";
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
        Department = Department is { } d ? DepartmentOf(d.Id) ?? d : null;
        foreach (var row in Lines)
        {
            row.Released = row.Released is { } r ? Choices.Lines.FirstOrDefault(x => x.ReleaseLineId == r.ReleaseLineId) ?? r : null;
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

/// <summary>The Returns view: the returns to stores in a list by step (Drafts, Posted) beside a tab for each one open.</summary>
public sealed class StoresReturnsState : RecordViewState<StoresReturnForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string PostedFolder = "Posted";

    private readonly IStoresReturnQueries _queries;
    private readonly IStoresReturnEditor _editor;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public StoresReturnsState(IStoresReturnQueries queries, IStoresReturnEditor editor, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, new FormTree([DraftsFolder, PostedFolder], new HashSet<string> { DraftsFolder, PostedFolder }), "New return", DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public IReadOnlyList<StoresReturnSummary> Summaries { get; private set; } = [];

    public StoresReturnChoices Choices { get; private set; } = new([], [], []);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override StoresReturnForm NewForm() => new(this, _queries, _editor, _logger);

    private static FormListEntry EntryOf(StoresReturnSummary r) => new(
        r.Id,
        r.Number ?? "Draft",
        $"{r.ReturnedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {r.Department}",
        r.Status == ReceiptStatus.Draft ? DraftsFolder : PostedFolder,
        $"{r.ReturnedOn:yyyy-MM-dd}/{r.Number}/{r.Id:D9}",
        r.UpdatedAt,
        r.Status == ReceiptStatus.Draft);

    private async Task LoadAsync()
    {
        var choices = await _queries.GetChoicesAsync(CancellationToken.None);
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

    internal Task DeleteAsync(int id, StoresReturnForm? asker) =>
        DeleteRecordAsync(id, asker, "Delete this draft return? This can't be undone.", () => _editor.DeleteAsync(id, CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
