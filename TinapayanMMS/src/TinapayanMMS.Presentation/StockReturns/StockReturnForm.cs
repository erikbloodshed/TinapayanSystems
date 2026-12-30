using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockReturns;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.StockReturns;

/// <summary>
/// One tab of the Returns view (docs/adr/0050): a return to a supplier, of goods that came on its purchase orders, or to
/// storage, of materials a department's transfers took, its lines typed straight into a table. Save keeps it as a draft and
/// moves no stock; Return saves it, moves its lines (out to the supplier, or back into storage), and locks it; Reopen
/// unlocks it, and the next Return moves only what changed.
/// </summary>
public sealed class StockReturnForm : RecordScreenState<StockReturnFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private static readonly string[] SavedProperties =
    [
        nameof(Status), nameof(StatusText), nameof(StatusTone), nameof(Number), nameof(RaisedText), nameof(TabTitle), nameof(CanEditLines), nameof(ShowsReturned),
        nameof(TakenOffText), nameof(CanPickParty),
    ];

    private readonly StockReturnsState _view;
    private readonly IStockReturnQueries _queries;
    private readonly IStockReturnEditor _editor;
    private readonly CurrentUserState _user;
    private readonly BehaviorSubject<StockReturnSummary?> _picks = new(null);
    private StockReturnDetail? _saved;
    private IReadOnlyList<ReturnSourceChoice> _sources = [];
    private (ReturnDirection Direction, int PartyId)? _sourcesOf;

    internal StockReturnForm(StockReturnsState view, IStockReturnQueries queries, IStockReturnEditor editor, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        _user = user;
        NewLine = () => Watched(new ReturnLineRow());
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Direction) or nameof(Supplier) or nameof(Department) && !IsBusyApplying)
            {
                _ = RunSafelyAsync(ReadSourcesAsync);
            }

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

        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => (History.IsDirty || EditingId == 0) && AreDetailsReady && CanEditLines);
        ReturnCommand = new ScreenCommand(() => RunSaveAsync(ReturnAsync), () => CanReturn);
        ReopenCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(
                $"Reopen {Number}? Stock stays as is until the next Return.",
                () => StepAsync(_editor.ReopenAsync, "reopened")),
            () => !History.IsDirty && AreDetailsReady && CanEdit && StockReturnRules.CanReopen(Status));
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && CanEditLines && !HasReturned);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && CanEditLines);
    }

    public StockReturnChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    /// <summary>Saves it, moves what each line says less what it moved before, and locks it.</summary>
    public ScreenCommand ReturnCommand { get; }

    /// <summary>Unlocks a returned one (asks first): a draft again, its stock as it is until the next Return.</summary>
    public ScreenCommand ReopenCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    public int RecordId => SelectedId ?? EditingId;

    /// <summary>What a Delete sends: the return as this form opened it, so one saved since is refused.</summary>
    internal StockReturnStep DeleteStep => new(EditingId, SavedVersionToSend);

    public string TabTitle => _saved?.Number ?? "New return";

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

    public ReturnStatus Status => _saved?.Status ?? ReturnStatus.Draft;

    public string? Number => _saved?.Number;

    public string StatusText => StockReturnsState.StatusText(Status);

    public FormTone StatusTone => StockReturnsState.ToneOf(Status);

    public string? RaisedText => _saved?.CreatedBy;

    public bool CanEdit => _user.CanEdit(AccessArea.Returns);

    /// <summary>Its header and lines can be typed into: a draft (never returned, or reopened), for someone with Edit.</summary>
    public bool CanEditLines => CanEdit && StockReturnRules.CanEdit(Status);

    /// <summary>Where it goes, and who to, can change: a draft that has moved nothing, and with no line typed yet.</summary>
    public bool CanPickParty => CanEditLines && !HasReturned && Lines.All(l => l.IsBlank);

    /// <summary>Return is offered: a draft with a line, or with a line taken off that it has to undo.</summary>
    public bool CanReturn => AreDetailsReady && CanEditLines && (Lines.Any(l => !l.IsBlank) || TakenOff.Count > 0);

    // Whether it has ever moved stock: then it's kept, never deleted, and goes where it went.
    private bool HasReturned => _saved?.Lines.Any(l => l.SettledItemId is not null) ?? false;

    /// <summary>Whether the Returned column shows: once something has moved.</summary>
    public bool ShowsReturned => HasReturned;

    private List<StockReturnLineDetail> TakenOff => _saved?.Lines.Where(l => l.Removed).ToList() ?? [];

    /// <summary>What's taken off and is undone on the next Return: "Flour 5 kg at Warehouse/A1".</summary>
    public string? TakenOffText => TakenOff.Count == 0
        ? null
        : "Taken off, undone on Return: " + string.Join(", ", TakenOff.Select(l =>
            $"{ItemName(l.SettledItemId)} {Amount(l.SettledStandardQuantity)} {StandardUnitOf(l.SettledItemId)} at {PlaceName(l.SettledLocationId ?? 0, l.SettledSublocation)}"));

    private ReturnDirection _direction;

    /// <summary>To the supplier, out of stock; or to storage, from a department, back into it.</summary>
    public ReturnDirection Direction { get => _direction; set => RaiseAndSetIfChanged(ref _direction, value); }

    /// <summary>Both ways, as the Return To picker lists them.</summary>
    public static IReadOnlyList<ReturnDirection> Directions { get; } = [ReturnDirection.ToSupplier, ReturnDirection.ToStorage];

    public static string DirectionText(ReturnDirection direction) => direction == ReturnDirection.ToSupplier ? "Supplier" : "Storage";

    private Choice? _supplier;

    public Choice? Supplier { get => _supplier; set => RaiseAndSetIfChanged(ref _supplier, value); }

    public IEnumerable<Choice> Suppliers => Choices.Suppliers.Where(s => s.IsActive || s.Id == Supplier?.Id);

    private DepartmentDetail? _department;

    public DepartmentDetail? Department { get => _department; set => RaiseAndSetIfChanged(ref _department, value); }

    public IEnumerable<DepartmentDetail> Departments => Choices.Departments.Where(d => d.IsActive || d.Id == Department?.Id);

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

    private string _reference = string.Empty;

    /// <summary>The supplier's return slip, or the department's.</summary>
    public string Reference { get => _reference; set => RaiseAndSetIfChanged(ref _reference, value ?? string.Empty); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<ReturnLineRow> Lines { get; } = [];

    /// <summary>The table's add rows and Insert Line's, each taking the day and reason of the row above it as it's first typed into.</summary>
    public Func<ReturnLineRow> NewLine { get; }

    private ReturnLineRow? _selectedLine;

    public ReturnLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    /// <summary>What a row can take back: what came from the supplier, or what the department's transfers took.</summary>
    public IReadOnlyList<ReturnSourceChoice> SourceChoices => _sources;

    public ReturnSourceChoice? SourceOf(ReturnLineRow row) => _sources.FirstOrDefault(s => s.Source.SourceLineId == row?.SourceLineId);

    /// <summary>The row's unit: its item's standard unit, which returns count in.</summary>
    public string UnitOf(ReturnLineRow row) => SourceOf(row) is { } source ? StandardUnitOf(source.Source.ItemId) : string.Empty;

    /// <summary>What has moved of a line, in its item's standard unit; marked while the row differs.</summary>
    public string ReturnedTextOf(ReturnLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (SettledLineOf(row) is not { } saved)
        {
            return string.Empty;
        }

        var differs = saved.SettledStandardQuantity != (row.Quantity ?? 0m) || saved.SettledLocationId != row.Location?.Id
            || !string.Equals(saved.SettledSublocation.Trim(), row.Sublocation.Trim(), StringComparison.OrdinalIgnoreCase);
        return differs ? $"{Amount(saved.SettledStandardQuantity)} *" : Amount(saved.SettledStandardQuantity);
    }

    /// <summary>The figure <see cref="ReturnedTextOf"/> shows, for its column to be sorted by; none for a line that hasn't moved.</summary>
    public decimal? ReturnedOf(ReturnLineRow row) => SettledLineOf(row)?.SettledStandardQuantity;

    // The line as saved, once it has moved stock.
    private StockReturnLineDetail? SettledLineOf(ReturnLineRow row) =>
        row.Id == 0 ? null : _saved?.Lines.FirstOrDefault(l => l.Id == row.Id && l.SettledItemId is not null);

    /// <summary>A received or transferred line as a row picks it, with what's left of it to take back.</summary>
    private string SourceText(ReturnSourceLine s)
    {
        var left = Math.Max(0m, s.Quantity - s.Returned);
        return $"{s.FormNumber} · {ItemName(s.ItemId)} · {PlaceName(s.LocationId, s.Sublocation)} · {Amount(left)} of {Amount(s.Quantity)} {StandardUnitOf(s.ItemId)} left";
    }

    private string PlaceName(int locationId, string sublocation)
    {
        var place = Choices.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "?";
        return sublocation.Length == 0 ? place : $"{place}/{sublocation}";
    }

    private string ItemName(int? itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId)?.Name ?? "?";

    private string StandardUnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    private static string Amount(decimal quantity) => quantity.ToString("#,0.####", CultureInfo.CurrentCulture);

    private int? PartyId => Direction == ReturnDirection.ToSupplier ? Supplier?.Id : Department?.Id;

    // What the supplier's orders brought in, or the department's transfers took, read again when who it's for changes.
    private async Task ReadSourcesAsync()
    {
        var party = PartyId is { } id ? (Direction, id) : ((ReturnDirection, int)?)null;
        if (party == _sourcesOf)
        {
            return;
        }

        _sourcesOf = party;
        var read = party is { } p ? await _queries.SourcesAsync(p.Item1, p.Item2, CancellationToken.None) : [];
        if (_sourcesOf == party)
        {
            TakeSources(read);
        }
    }

    private void TakeSources(IReadOnlyList<ReturnSourceLine> read)
    {
        _sources = [.. read.Select(s => new ReturnSourceChoice(s, SourceText(s), $"{s.FormNumber} · {ItemName(s.ItemId)}"))];
        RaisePropertyChanged(nameof(SourceChoices));
    }

    public void Pick(StockReturnSummary stockReturn)
    {
        ArgumentNullException.ThrowIfNull(stockReturn);
        if (stockReturn.Id != SelectedId || EditingId != stockReturn.Id)
        {
            SelectedId = stockReturn.Id;
            AreDetailsReady = false;
            _picks.OnNext(stockReturn);
        }
    }

    private async Task LoadDetailsAsync(StockReturnSummary? stockReturn, CancellationToken cancellationToken)
    {
        if (stockReturn is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(stockReturn.Id, cancellationToken);
        var party = detail.Direction == ReturnDirection.ToSupplier ? detail.SupplierId : detail.DepartmentId;
        var sources = party is { } id ? await _queries.SourcesAsync(detail.Direction, id, cancellationToken) : [];
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail, sources);
    }

    private void LoadIntoForm(StockReturnDetail detail, IReadOnlyList<ReturnSourceLine> sources)
    {
        if (detail.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = detail;
        _sourcesOf = (detail.Direction, (detail.Direction == ReturnDirection.ToSupplier ? detail.SupplierId : detail.DepartmentId) ?? 0);
        TakeSources(sources);
        ApplyRestore(() =>
        {
            EditingId = detail.Id;
            SavedVersion = detail.UpdatedAt;
            Show(ToSnapshot(detail));
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaiseSaved();
    }

    private void RaiseSaved()
    {
        foreach (var name in SavedProperties)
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
        _sourcesOf = null;
        TakeSources([]);
        ApplyRestore(() =>
        {
            EditingId = 0;
            SavedVersion = null;
            SelectedId = null;
            Show(new StockReturnFormSnapshot(0, ReturnDirection.ToSupplier, null, null, _view.Today, string.Empty, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSaved();
    }

    private static StockReturnFormSnapshot ToSnapshot(StockReturnDetail d) => new(
        d.Id, d.Direction, d.SupplierId, d.DepartmentId, d.ReturnedOn, d.Reference ?? string.Empty, d.Remarks ?? string.Empty,
        [.. d.Lines.Where(l => !l.Removed).Select(l => new ReturnLineSnapshot(
            l.Id, l.ReceivedLineId ?? l.IssuedLineId, l.Quantity, l.LocationId, l.Sublocation, l.ReturnedOn, l.Reason ?? string.Empty))]);

    private void Show(StockReturnFormSnapshot s)
    {
        EditingId = s.EditingId;
        Direction = s.Direction;
        Supplier = Choices.Suppliers.FirstOrDefault(x => x.Id == s.SupplierId);
        Department = Choices.Departments.FirstOrDefault(d => d.Id == s.DepartmentId);
        _returnedOn = s.ReturnedOn;
        RaisePropertyChanged(nameof(ReturnedOnValue));
        Reference = s.Reference;
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(new ReturnLineRow
            {
                Id = line.Id,
                SourceLineId = line.SourceLineId,
                Quantity = line.Quantity,
                Location = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId),
                Sublocation = line.Sublocation,
                ReturnedOn = line.ReturnedOn,
                Reason = line.Reason,
            }));
        }

        SelectedLine = null;
    }

    // A blank row, new or put back by Undo, is started by the first thing typed into it.
    private ReturnLineRow Watched(ReturnLineRow row)
    {
        var started = !row.IsBlank;
        row.PropertyChanged += (_, e) =>
        {
            if (!started && !IsBusyApplying)
            {
                started = true;
                StartRow(row, e.PropertyName);
            }

            OnLineChanged(row, e);
        };
        return row;
    }

    // A row first typed into takes the day and the reason of the row above it, or the return's date, unless that's what was typed.
    private void StartRow(ReturnLineRow row, string? typed)
    {
        var at = Lines.IndexOf(row);
        var above = (at < 0 ? Lines : Lines.Take(at)).LastOrDefault(l => l != row && !l.IsBlank);
        if (typed != nameof(ReturnLineRow.ReturnedOn) && row.ReturnedOn is null)
        {
            row.ReturnedOn = above?.ReturnedOn ?? _returnedOn;
        }

        if (typed != nameof(ReturnLineRow.Reason) && row.Reason.Length == 0 && above is not null)
        {
            row.Reason = above.Reason;
        }
    }

    // A row's line picked starts it at the place that line came into, or left, with all that's left of it.
    private void OnLineChanged(ReturnLineRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying && e.PropertyName == nameof(ReturnLineRow.SourceLineId) && SourceOf(row) is { Source: var source })
        {
            row.Location = Choices.Locations.FirstOrDefault(l => l.Id == source.LocationId);
            row.Sublocation = source.Sublocation;
            row.Quantity ??= Math.Max(0m, source.Quantity - source.Returned) is > 0m and var left ? left : null;
        }

        RaisePropertyChanged(nameof(CanReturn));
        RaisePropertyChanged(nameof(CanPickParty));
        History.RefreshDirty();
    }

    public StockReturnFormSnapshot Snapshot() => CaptureSnapshot();

    protected override StockReturnFormSnapshot CaptureSnapshot() =>
        new(EditingId, Direction, Supplier?.Id, Department?.Id, _returnedOn, Reference, Remarks, [.. Lines.ToSave(static l => l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(StockReturnFormSnapshot snapshot, StockReturnFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
        _ = RunSafelyAsync(ReadSourcesAsync);
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && (CanEditLines || EditingId == 0);

    protected override string UnsavedChangesName => _saved?.Number ?? "the new return";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override async Task RevertToSavedAsync()
    {
        if (EditingId != 0)
        {
            await ShowSavedAsync(EditingId, readList: false);
        }
        else
        {
            StartNew();
        }
    }

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private StockReturnSaveRequest Request()
    {
        var toSupplier = Direction == ReturnDirection.ToSupplier;
        return new(
            new StockReturnDetail(
                EditingId, Number ?? string.Empty, Direction, Status, _returnedOn, toSupplier ? Supplier?.Id : null, toSupplier ? null : Department?.Id,
                Kept(Reference), Kept(Remarks), 0, null, null,
                [.. Lines.ToSave(static l => l.IsBlank).Select(l => new StockReturnLineDetail(
                    l.Id, toSupplier ? l.SourceLineId : null, toSupplier ? null : l.SourceLineId, l.Quantity ?? 0m, l.Location?.Id ?? 0, l.Sublocation,
                    l.ReturnedOn ?? _returnedOn, Kept(l.Reason)))]),
            SavedVersionToSend, SaveKeyToSend);
    }

    private async Task SaveAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} saved as a draft.";
    }

    private async Task ReturnAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        await ShowSavedAsync(await _editor.ReturnAsync(Request(), CancellationToken.None));
        SuccessMessage = Direction == ReturnDirection.ToSupplier
            ? $"{Number} returned to {Supplier?.Name}. Stock deducted."
            : $"{Number} returned. Stock added.";
    }

    private async Task StepAsync(Func<StockReturnStep, CancellationToken, Task> take, string done)
    {
        await take(new StockReturnStep(EditingId, SavedVersionToSend), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} is {done}.";
    }

    private async Task ShowSavedAsync(int id, bool readList = true)
    {
        if (readList)
        {
            await LoadCommand.ExecuteAsync();
        }

        var detail = await _queries.GetAsync(id, CancellationToken.None);
        var party = detail.Direction == ReturnDirection.ToSupplier ? detail.SupplierId : detail.DepartmentId;
        var sources = party is { } p ? await _queries.SourcesAsync(detail.Direction, p, CancellationToken.None) : [];
        SelectedId = id;
        LoadIntoForm(detail, sources);
    }

    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedId };

    internal void TakeLoad(Load load)
    {
        ArgumentNullException.ThrowIfNull(load);
        KeepNewFormCurrent(SelectedId is null, () => ReturnedOnValue = _view.Today);
        Supplier = Supplier is { } s ? Choices.Suppliers.FirstOrDefault(x => x.Id == s.Id) : null;
        Department = Department is { } d ? Choices.Departments.FirstOrDefault(x => x.Id == d.Id) : null;
        foreach (var row in Lines)
        {
            row.Location = row.Location is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        }

        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
    }

    internal async Task EndLoadAsync(Load load)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (load.SavedSince && SelectedId is { } id)
        {
            await ShowSavedAsync(id, readList: false);
        }
        else
        {
            // What's left to take back changes with every return and delivery: read it again with the list.
            _sourcesOf = null;
            await ReadSourcesAsync();
        }

        OpenRecordAskedFor();
    }

    protected override int? FindRecordByName(string text) =>
        _view.Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.Summaries.FirstOrDefault(r => r.Id == id) is not { } stockReturn)
        {
            return false;
        }

        Pick(stockReturn);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
