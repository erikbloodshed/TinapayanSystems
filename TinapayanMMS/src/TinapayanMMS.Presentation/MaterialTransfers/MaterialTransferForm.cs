using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.MaterialTransfers;

/// <summary>
/// One tab of the Material Transfers view (docs/adr/0050): a transfer's form with its own undo, its lines typed straight into
/// a table, as the department's slip has them. Save keeps it as a draft and moves no stock; Transfer saves it, takes its
/// lines out of stock, and locks it; Reopen unlocks it, and the next Transfer moves only what changed.
/// </summary>
public sealed partial class MaterialTransferForm : RecordScreenState<MaterialTransferFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private static readonly string[] SavedProperties =
    [
        nameof(Status), nameof(StatusText), nameof(Number), nameof(RaisedText), nameof(TabTitle), nameof(CanEditLines), nameof(ShowsTransferred),
        nameof(TakenOffText), nameof(TotalText), nameof(UncostedText),
    ];

    private readonly MaterialTransfersState _view;
    private readonly IMaterialTransferQueries _queries;
    private readonly IMaterialTransferEditor _editor;
    private readonly CurrentUserState _user;
    private readonly BehaviorSubject<MaterialTransferSummary?> _picks = new(null);
    private MaterialTransferDetail? _saved;

    internal MaterialTransferForm(
        MaterialTransfersState view, IMaterialTransferQueries queries, IMaterialTransferEditor editor, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        _user = user;
        NewLine = () => Watched(new TransferLineRow());
        DepartmentPicker = new CategoryPicker<DepartmentDetail>(
            () => Department, department => AsUndoStep(() => Department = department), () => Departments, d => d.Name,
            () => DepartmentSearchText, text => DepartmentSearchText = text, AskToAddDepartmentAsync, view.AddDepartmentAsync, RunSafelyAsync,
            message => SuccessMessage = message, ex => ShowFailure(ex), allowEmpty: false);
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

        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => (History.IsDirty || EditingId == 0) && AreDetailsReady && CanEditLines);
        TransferCommand = new ScreenCommand(
            () => BelowZeroWarning() is { Length: > 0 } warning
                ? RunWithConfirmationAsync(warning + "Transfer it anyway?", () => RunSaveAsync(TransferAsync))
                : RunSaveAsync(TransferAsync),
            () => CanTransfer);
        ReopenCommand = new ScreenCommand(
            () => RunWithConfirmationAsync(
                $"Reopen {Number}? Stock stays as is until the next Transfer.",
                () => StepAsync(_editor.ReopenAsync, "reopened")),
            () => !History.IsDirty && AreDetailsReady && CanEdit && MaterialTransferRules.CanReopen(Status));
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && CanEditLines && !HasTransferred);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && CanEditLines);
    }

    public MaterialTransferChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    /// <summary>Saves it, takes what each line says less what it took before out of stock, and locks it.</summary>
    public ScreenCommand TransferCommand { get; }

    /// <summary>Unlocks a transferred one (asks first): a draft again, its stock as it is until the next Transfer.</summary>
    public ScreenCommand ReopenCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    public int RecordId => SelectedId ?? EditingId;

    /// <summary>What a Delete sends: the transfer as this form opened it, so one saved since is refused.</summary>
    internal MaterialTransferStep DeleteStep => new(EditingId, SavedVersionToSend);

    public string TabTitle => _saved?.Number ?? "New transfer";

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

    public MaterialTransferStatus Status => _saved?.Status ?? MaterialTransferStatus.Draft;

    public string? Number => _saved?.Number;

    public string StatusText => MaterialTransfersState.StatusText(Status);

    public string? RaisedText => _saved?.CreatedBy;

    public bool CanEdit => _user.CanEdit(AccessArea.MaterialTransfers);

    /// <summary>Its header and lines can be typed into: a draft (never transferred, or reopened), for someone with Edit.</summary>
    public bool CanEditLines => CanEdit && MaterialTransferRules.CanEdit(Status);

    /// <summary>Transfer is offered: a draft with a line, or with a line taken off that it has to put back.</summary>
    public bool CanTransfer => AreDetailsReady && CanEditLines && (Lines.Any(l => !l.IsBlank) || TakenOff.Count > 0);

    /// <summary>Whether it has ever taken stock out: then it's kept, never deleted.</summary>
    private bool HasTransferred => _saved?.Lines.Any(l => l.SettledItemId is not null) ?? false;

    /// <summary>Whether the Transferred column shows: once something has been transferred.</summary>
    public bool ShowsTransferred => HasTransferred;

    // The lines taken off a reopened transfer, kept by the server until Transfer puts their stock back.
    private List<IssuedLineDetail> TakenOff => _saved?.Lines.Where(l => l.Removed).ToList() ?? [];

    /// <summary>What's taken off and comes back on the next Transfer: "Flour 5 kg from Warehouse/A1".</summary>
    public string? TakenOffText => TakenOff.Count == 0
        ? null
        : "Taken off, back into stock on Transfer: " + string.Join(", ", TakenOff.Select(l =>
            $"{ItemName(l.SettledItemId)} {Amount(l.SettledStandardQuantity)} {StandardUnitOf(l.SettledItemId)} from {PlaceName(l.SettledLocationId ?? 0, l.SettledSublocation)}"));

    private DateOnly _transferredOn;

    public DateOnly? TransferredOnValue
    {
        get => _transferredOn;
        set
        {
            if (value is { } day && day != _transferredOn)
            {
                _transferredOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private string _slipNumber = string.Empty;

    /// <summary>The number on the department's paper slip.</summary>
    public string SlipNumber { get => _slipNumber; set => RaiseAndSetIfChanged(ref _slipNumber, value ?? string.Empty); }

    private string _receivedBy = string.Empty;

    /// <summary>Who took the materials for the department.</summary>
    public string ReceivedBy { get => _receivedBy; set => RaiseAndSetIfChanged(ref _receivedBy, value ?? string.Empty); }

    private DepartmentDetail? _department;

    /// <summary>The department the materials go to (Settings → Departments).</summary>
    public DepartmentDetail? Department { get => _department; set => RaiseAndSetIfChanged(ref _department, value); }

    /// <summary>The departments in use, and the transfer's own.</summary>
    public IEnumerable<DepartmentDetail> Departments => Choices.Departments.Where(d => d.IsActive || d.Id == Department?.Id);

    /// <summary>The Department picker: a name typed that isn't a department yet is offered as a new one.</summary>
    public CategoryPicker<DepartmentDetail> DepartmentPicker { get; }

    /// <summary>What's typed into the Department picker, which it settles as it's left (DepartmentPicker).</summary>
    public string DepartmentSearchText { get; set; } = string.Empty;

    /// <summary>Asks whether to add a department of the name typed, starting with it: the name to add, or null if cancelled.</summary>
    public Interaction<string, string?> PromptForNewDepartment { get; } = new();

    // A name typed that isn't a department in use: one out of use isn't added again but pointed to; any other is asked about.
    private async Task<string?> AskToAddDepartmentAsync(string typed)
    {
        if (Choices.Departments.FirstOrDefault(d => !d.IsActive && string.Equals(d.Name, typed, StringComparison.OrdinalIgnoreCase)) is { } retired)
        {
            ErrorMessage = $"{retired.Name} is out of use. Tick Active on it in Settings → Departments to transfer to it again.";
            return null;
        }

        return await PromptForNewDepartment.Handle(typed);
    }

    private LocationDetail? _location;

    /// <summary>Where its lines are taken from, as a rule: a line picked starts there.</summary>
    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<TransferLineRow> Lines { get; } = [];

    /// <summary>
    /// The table's add rows and Insert Line's: empty, as its empty rows are drawn, each taking the day of the row above it,
    /// or the transfer's, as it's first typed into.
    /// </summary>
    public Func<TransferLineRow> NewLine { get; }

    private TransferLineRow? _selectedLine;

    public TransferLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    public IEnumerable<ReceivingItemChoice> ItemsFor(TransferLineRow row) => Choices.Items.Where(i => i.IsActive || i.Id == row.Item?.Id);

    /// <summary>The units a line picks from: its item's, and the one it was saved in, which its item may no longer have (docs/adr/0044).</summary>
    public IReadOnlyList<UnitOfMeasureDetail> UnitsFor(TransferLineRow row) => row.Item is not { } item
        ? []
        : [.. new int?[] { item.IssuingUnitId, item.StandardUnitId, item.PurchasingUnitId, SavedLineOf(row, item)?.UnitId }.OfType<int>().Distinct()
            .Select(id => Choices.Units.FirstOrDefault(u => u.Id == id)).OfType<UnitOfMeasureDetail>()];

    /// <summary>
    /// The places a line can be taken from, each with what's there: the places its item is at, the row's own, and its item's
    /// default place. Most first.
    /// </summary>
    public IReadOnlyList<TransferPlace> PlacesFor(TransferLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Item is not { } item)
        {
            return [];
        }

        var places = Choices.Stock.Where(s => s.ItemId == item.Id && s.Quantity != 0m)
            .OrderByDescending(s => s.Quantity).Select(s => PlaceOf(item.Id, s.LocationId, s.Sublocation)).ToList();
        foreach (var (locationId, sublocation) in new[] { (row.Place?.LocationId, row.Place?.Sublocation ?? string.Empty), (item.DefaultLocationId, item.DefaultSublocation) })
        {
            if (locationId is { } id && !places.Any(p => p.LocationId == id && SamePlace(p.Sublocation, sublocation)))
            {
                places.Add(PlaceOf(item.Id, id, sublocation));
            }
        }

        return places;
    }

    /// <summary>What's been transferred of a line, in its own unit, while it's still of its item; marked while the row differs.</summary>
    public string TransferredTextOf(TransferLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (SettledLineOf(row) is not { SettledItemId: { } settledItem } saved)
        {
            return string.Empty;
        }

        var text = TransferredOf(row) is { } transferred ? Amount(transferred) : $"{Amount(saved.SettledStandardQuantity)} {StandardUnitOf(settledItem)} of {ItemName(settledItem)}";
        return Waits(row, saved) ? $"{text} *" : text;
    }

    /// <summary>The figure <see cref="TransferredTextOf"/> shows, for its column to be sorted by; none for a line that has moved nothing, or moved another item.</summary>
    public decimal? TransferredOf(TransferLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (SettledLineOf(row) is not { } saved || saved.SettledItemId != row.Item?.Id)
        {
            return null;
        }

        var factor = saved.UnitId == row.Unit?.Id && saved.UomFactor > 0m ? saved.UomFactor : (row.Item is { } i && row.Unit is { } u ? ReceivedLineRow.FactorOf(i, u.Id) : null) ?? 1m;
        return saved.SettledStandardQuantity / factor;
    }

    // The line as saved, once it has moved stock.
    private IssuedLineDetail? SettledLineOf(TransferLineRow row) =>
        row.LineId == 0 ? null : _saved?.Lines.FirstOrDefault(l => l.Id == row.LineId && l.SettledItemId is not null);

    // Whether a saved line differs from what it last transferred, as Transfer would move it.
    private static bool Waits(TransferLineRow row, IssuedLineDetail saved) =>
        saved.SettledItemId != row.Item?.Id || saved.SettledLocationId != row.Place?.LocationId
        || !SamePlace(saved.SettledSublocation, row.Place?.Sublocation ?? string.Empty)
        || (row.Item is { } item && row.Unit is { } unit
            && (saved.UnitId == unit.Id && saved.UomFactor > 0m ? saved.UomFactor : ReceivedLineRow.FactorOf(item, unit.Id) ?? 0m) * (row.Quantity ?? 0m) != saved.SettledStandardQuantity);

    /// <summary>
    /// Where the shop allows negative stock, the places this Transfer takes below 0, as the warning before it asks
    /// (StockRules.BelowZeroWarning): what each place's lines take, less what they took when last transferred, against
    /// what's there now. Empty where nothing goes below 0 or the shop doesn't allow it, as the server then refuses it.
    /// </summary>
    private string BelowZeroWarning()
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var taking = Lines
            .Where(l => l is { IsBlank: false, Item.IsStocked: true, Place: not null, Unit: not null })
            .Select(l => (ItemId: l.Item!.Id, l.Place!.LocationId, Sublocation: l.Place.Sublocation.Trim().ToUpperInvariant(), Shown: l.Place.Sublocation.Trim(),
                Quantity: (SavedLineOf(l, l.Item) is { } saved && saved.UnitId == l.Unit!.Id && saved.UomFactor > 0m ? saved.UomFactor : ReceivedLineRow.FactorOf(l.Item, l.Unit!.Id) ?? 1m)
                    * (l.Quantity ?? 0m)));
        var took = (_saved?.Lines ?? []).Where(l => l is { SettledItemId: not null, SettledBringsStock: true, SettledLocationId: not null })
            .Select(l => (ItemId: l.SettledItemId!.Value, LocationId: l.SettledLocationId!.Value, Sublocation: l.SettledSublocation.Trim().ToUpperInvariant(), Shown: l.SettledSublocation.Trim(),
                Quantity: -l.SettledStandardQuantity));
        var below = taking.Concat(took)
            .GroupBy(t => (t.ItemId, t.LocationId, t.Sublocation))
            .Select(g => (g.Key, g.First().Shown, More: g.Sum(t => t.Quantity),
                There: Choices.Stock.Where(s => s.ItemId == g.Key.ItemId && s.LocationId == g.Key.LocationId && SamePlace(s.Sublocation, g.Key.Sublocation)).Sum(s => s.Quantity)))
            .Where(p => p.More > 0m && p.More > p.There)
            .Select(p => StockRules.BelowZeroLine(
                ItemName(p.Key.ItemId), PlaceName(p.Key.LocationId, p.Shown), p.There, p.More, StandardUnitOf(p.Key.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    // The line as saved, while the row is still of its item.
    private IssuedLineDetail? SavedLineOf(TransferLineRow row, ReceivingItemChoice item) =>
        row.LineId == 0 ? null : _saved?.Lines.FirstOrDefault(l => l.Id == row.LineId && l.ItemId == item.Id);

    private TransferPlace PlaceOf(int itemId, int locationId, string sublocation)
    {
        var there = Choices.Stock.Where(s => s.ItemId == itemId && s.LocationId == locationId && SamePlace(s.Sublocation, sublocation)).Sum(s => s.Quantity);
        var name = PlaceName(locationId, sublocation);
        return new(locationId, sublocation, $"{name} · {Amount(there)} {StandardUnitOf(itemId)}", name);
    }

    private static bool SamePlace(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private string PlaceName(int locationId, string sublocation)
    {
        var place = Choices.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "?";
        return sublocation.Length == 0 ? place : $"{place}/{sublocation}";
    }

    private string ItemName(int? itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId)?.Name ?? "?";

    private string StandardUnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    private static string Amount(decimal quantity) => quantity.ToString("#,0.####", CultureInfo.CurrentCulture);

    // Where a line picked starts: the most of it at the transfer's location, else its default place, else wherever there's most.
    private TransferPlace? StartingPlace(ReceivingItemChoice item)
    {
        var stock = Choices.Stock.Where(s => s.ItemId == item.Id && s.Quantity > 0m).OrderByDescending(s => s.Quantity).ToList();
        if (stock.FirstOrDefault(s => s.LocationId == Location?.Id) is { } here)
        {
            return PlaceOf(item.Id, here.LocationId, here.Sublocation);
        }

        if (item.DefaultLocationId is { } home)
        {
            return PlaceOf(item.Id, home, item.DefaultSublocation);
        }

        return stock.FirstOrDefault() is { } most ? PlaceOf(item.Id, most.LocationId, most.Sublocation)
            : Location is { } location ? PlaceOf(item.Id, location.Id, string.Empty) : null;
    }

    public void Pick(MaterialTransferSummary transfer)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        if (transfer.Id != SelectedId || EditingId != transfer.Id)
        {
            SelectedId = transfer.Id;
            AreDetailsReady = false;
            _picks.OnNext(transfer);
        }
    }

    private async Task LoadDetailsAsync(MaterialTransferSummary? transfer, CancellationToken cancellationToken)
    {
        if (transfer is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(transfer.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(MaterialTransferDetail detail)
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
        ApplyRestore(() =>
        {
            EditingId = 0;
            SavedVersion = null;
            SelectedId = null;
            Show(new MaterialTransferFormSnapshot(0, _view.Today, null, _user.StartingLocation(Choices.Locations)?.Id, string.Empty, string.Empty, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSaved();
    }

    private static MaterialTransferFormSnapshot ToSnapshot(MaterialTransferDetail d) => new(
        d.Id, d.TransferredOn, d.DepartmentId, d.LocationId, d.SlipNumber ?? string.Empty, d.ReceivedBy ?? string.Empty, d.Remarks ?? string.Empty,
        [.. d.Lines.Where(l => !l.Removed).Select(l => new TransferLineSnapshot(l.Id, l.ItemId, l.UnitId, l.Quantity, l.LocationId, l.Sublocation, l.IssuedOn))]);

    private void Show(MaterialTransferFormSnapshot s)
    {
        EditingId = s.EditingId;
        _transferredOn = s.TransferredOn;
        RaisePropertyChanged(nameof(TransferredOnValue));
        SlipNumber = s.SlipNumber;
        ReceivedBy = s.ReceivedBy;
        Department = Choices.Departments.FirstOrDefault(d => d.Id == s.DepartmentId);
        Location = Choices.Locations.FirstOrDefault(l => l.Id == s.LocationId);
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            var item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId);
            Lines.Add(Watched(new TransferLineRow
            {
                LineId = line.LineId,
                Item = item,
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                Place = line.LocationId is { } at && item is not null ? PlaceOf(item.Id, at, line.Sublocation) : null,
                IssuedOn = line.IssuedOn,
            }));
        }

        SelectedLine = null;
    }

    // A blank row, new or put back by Undo, is started by the first thing typed into it.
    private TransferLineRow Watched(TransferLineRow row)
    {
        var started = !row.IsBlank;
        row.PropertyChanged += (_, e) =>
        {
            if (!started && !IsBusyApplying)
            {
                started = true;
                if (e.PropertyName != nameof(TransferLineRow.IssuedOn) && row.IssuedOn is null)
                {
                    var at = Lines.IndexOf(row);
                    row.IssuedOn = (at < 0 ? Lines : Lines.Take(at)).LastOrDefault(l => l != row && !l.IsBlank)?.IssuedOn ?? _transferredOn;
                }
            }

            OnLineChanged(row, e);
        };
        return row;
    }

    // A line's item picked starts it in its issuing unit, at the place it's most likely taken from.
    private void OnLineChanged(TransferLineRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying && e.PropertyName == nameof(TransferLineRow.Item) && row.Item is { } item)
        {
            row.Unit = Choices.Units.FirstOrDefault(u => u.Id == (item.IssuingUnitId ?? item.StandardUnitId));
            row.Place = StartingPlace(item);
        }

        RaisePropertyChanged(nameof(CanTransfer));
        RaisePropertyChanged(nameof(TotalText));
        History.RefreshDirty();
    }

    public MaterialTransferFormSnapshot Snapshot() => CaptureSnapshot();

    protected override MaterialTransferFormSnapshot CaptureSnapshot() =>
        new(EditingId, _transferredOn, Department?.Id, Location?.Id, SlipNumber, ReceivedBy, Remarks, [.. Lines.ToSave(static l => l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(MaterialTransferFormSnapshot snapshot, MaterialTransferFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && (CanEditLines || EditingId == 0);

    protected override string UnsavedChangesName => _saved?.Number ?? "the new transfer";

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

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private MaterialTransferSaveRequest Request() => new(
        new MaterialTransferDetail(
            EditingId, Number ?? string.Empty, Status, _transferredOn, Department?.Id ?? 0, Location?.Id ?? 0, Kept(SlipNumber), Kept(ReceivedBy), Kept(Remarks),
            0, null, null,
            [.. Lines.ToSave(static l => l.IsBlank).Select(l => new IssuedLineDetail(
                l.LineId, l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, l.Place?.LocationId ?? 0, l.Place?.Sublocation ?? string.Empty,
                l.IssuedOn ?? _transferredOn))]),
        SavedVersionToSend, SaveKeyToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} saved as a draft.";
    }

    private async Task TransferAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        await ShowSavedAsync(await _editor.TransferAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} transferred. Stock deducted.";
    }

    private async Task StepAsync(Func<MaterialTransferStep, CancellationToken, Task> take, string done)
    {
        await take(new MaterialTransferStep(EditingId, SavedVersionToSend), CancellationToken.None);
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
        ArgumentNullException.ThrowIfNull(load);
        KeepNewFormCurrent(SelectedId is null, () =>
        {
            TransferredOnValue = _view.Today;
            Location = _user.StartingLocation(Choices.Locations);
        });
        Department = Department is { } d ? Choices.Departments.FirstOrDefault(x => x.Id == d.Id) : null;
        Location = Location is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Unit = row.Unit is { } u ? Choices.Units.FirstOrDefault(x => x.Id == u.Id) : null;
            row.Place = row.Place is { } p && row.Item is { } item ? PlaceOf(item.Id, p.LocationId, p.Sublocation) : null;
        }

        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
    }

    internal async Task EndLoadAsync(Load load)
    {
        ArgumentNullException.ThrowIfNull(load);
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
        if (_view.Summaries.FirstOrDefault(r => r.Id == id) is not { } transfer)
        {
            return false;
        }

        Pick(transfer);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
