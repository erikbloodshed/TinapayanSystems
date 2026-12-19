using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>A transfer's line, typed straight into its table: the item, one of its lots with stock at its place, where it goes, how much.</summary>
public sealed class StockTransferLineRow : ObservableRow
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
    /// Its item's standard unit as its quantity was typed (docs/adr/0044): the item read again in another, the save refuses
    /// the line until it's typed again.
    /// </summary>
    public int? TypedInUnitId { get; set; }

    private LotAtPlace? _lot;

    public LotAtPlace? Lot { get => _lot; set => RaiseAndSetIfChanged(ref _lot, value); }

    private decimal? _quantity;

    public decimal? Quantity
    {
        get => _quantity;
        set
        {
            if (RaiseAndSetIfChanged(ref _quantity, value))
            {
                TypedInUnitId = Item?.StandardUnitId;
            }
        }
    }

    private LocationDetail? _to;

    public LocationDetail? To { get => _to; set => RaiseAndSetIfChanged(ref _to, value); }

    private string _toSublocation = string.Empty;

    public string ToSublocation { get => _toSublocation; set => RaiseAndSetIfChanged(ref _toSublocation, value ?? string.Empty); }

    /// <summary>Blank while nothing of its own is typed: where it goes comes from the form's To, for every new line.</summary>
    public bool IsBlank => Item is null && Lot is null && Quantity is null;

    public StockTransferLineSnapshot ToSnapshot() =>
        new(Item?.Id, Lot?.LotId, Lot?.LotNumber, Lot?.ExpiryDate, Lot?.LocationId, Lot?.Sublocation, To?.Id, ToSublocation, Quantity, TypedInUnitId);
}

public sealed record StockTransferLineSnapshot(
    int? ItemId, int? LotId, string? LotNumber, DateOnly? ExpiryDate, int? LocationId, string? Sublocation, int? ToLocationId, string ToSublocation, decimal? Quantity,
    int? TypedInUnitId = null);

public sealed record StockTransferFormSnapshot(int EditingId, DateOnly TransferredOn, string Remarks, IReadOnlyList<StockTransferLineSnapshot> Lines)
    : IFormSnapshot<StockTransferFormSnapshot>
{
    private static readonly StockTransferLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(StockTransferFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Transfers view: a transfer's form with its own undo, its lines typed straight into a table, each a lot
/// with stock at its place and where it goes. From and To above the table help: From narrows the lots and Add by Location
/// brings everything there; To is where each new line goes. Save keeps a draft; Post numbers it (ST) and moves its lots;
/// it only shows after (docs/adr/0024).
/// </summary>
public sealed class StockTransferForm : RecordScreenState<StockTransferFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    public const string PostQuestion = "Post this transfer? Its lots move at once, and it can't be changed after.";

    private readonly StockTransfersState _view;
    private readonly IStockTransferQueries _queries;
    private readonly IStockTransferEditor _editor;
    private readonly BehaviorSubject<StockTransferSummary?> _picks = new(null);
    private StockTransferDetail? _saved;

    internal StockTransferForm(StockTransfersState view, IStockTransferQueries queries, IStockTransferEditor editor, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        NewLine = () => Watched(new StockTransferLineRow { To = To, ToSublocation = ToSublocation });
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
        PostCommand = new ScreenCommand(() => RunWithConfirmationAsync(BelowZeroWarning() + PostQuestion, PostAsync), () => AreDetailsReady && !IsPosted);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && !IsPosted);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && !IsPosted);
        AddByLocationCommand = ScreenCommand.Of(AddByLocation, () => From is not null && !IsPosted);
    }

    /// <summary>Adds a line for every lot with stock at From (on its shelf, when one is typed), all of it, going To.</summary>
    public ScreenCommand AddByLocationCommand { get; }

    private LocationDetail? _from;

    /// <summary>Where the lots come from: narrows the lots each line picks from, and what Add by Location brings. Not saved.</summary>
    public LocationDetail? From { get => _from; set => RaiseAndSetIfChanged(ref _from, value); }

    private string _fromSublocation = string.Empty;

    public string FromSublocation { get => _fromSublocation; set => RaiseAndSetIfChanged(ref _fromSublocation, value ?? string.Empty); }

    private LocationDetail? _to;

    /// <summary>Where each new line goes. Not saved: each line keeps its own.</summary>
    public LocationDetail? To { get => _to; set => RaiseAndSetIfChanged(ref _to, value); }

    private string _toSublocation = string.Empty;

    public string ToSublocation { get => _toSublocation; set => RaiseAndSetIfChanged(ref _toSublocation, value ?? string.Empty); }

    /// <summary>The locations a line goes to: those in use, and its own.</summary>
    public IEnumerable<LocationDetail> LocationsFor(LocationDetail? own) => Choices.Locations.Where(l => l.IsActive || l.Id == own?.Id);

    private void AddByLocation()
    {
        if (From is not { } from)
        {
            return;
        }

        var shelf = FromSublocation.Trim();
        var taken = Lines.Where(l => l.Lot is not null).Select(l => l.Lot!).ToHashSet();
        var blanks = Lines.Where(l => l.IsBlank).ToList();
        foreach (var blank in blanks)
        {
            Lines.Remove(blank);
        }

        foreach (var lot in Choices.Lots.Where(l => l.HoldsStock && l.LocationId == from.Id
            && (shelf.Length == 0 || string.Equals(l.Sublocation, shelf, StringComparison.OrdinalIgnoreCase))
            && !taken.Contains(l)))
        {
            Lines.Add(Watched(new StockTransferLineRow
            {
                Item = Choices.Items.FirstOrDefault(i => i.Id == lot.ItemId), Lot = lot, To = To, ToSublocation = ToSublocation, Quantity = lot.Quantity,
            }));
        }
    }

    public StockControlChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand PostCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? (EditingId == 0 ? "New transfer" : "Draft transfer");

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

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<StockTransferLineRow> Lines { get; } = [];

    public Func<StockTransferLineRow> NewLine { get; }

    private StockTransferLineRow? _selectedLine;

    public StockTransferLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    public IEnumerable<ReceivingItemChoice> ItemsFor(StockTransferLineRow row) =>
        Choices.Items.Where(i => i.Id == row.Item?.Id || Choices.Lots.Any(l => l.ItemId == i.Id));

    /// <summary>The line's item's lots with stock, each at its place (at From, when it's picked); the line's own lot too, on a posted transfer.</summary>
    public IEnumerable<LotAtPlace> LotsFor(StockTransferLineRow row) => row.Item is not { } item
        ? []
        : Choices.Lots.Where(l => l.ItemId == item.Id && (From is null || l.LocationId == From.Id)).Concat(row.Lot is { } own && !Choices.Lots.Contains(own) ? [own] : []);

    /// <summary>A lot as the picker shows it: "L1 · Warehouse/A1 · 50 kg".</summary>
    public string LotText(LotAtPlace lot) =>
        $"{lot.LotNumber} · {(lot.Sublocation.Length == 0 ? lot.Location : $"{lot.Location}/{lot.Sublocation}")} · {lot.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitOf(lot.ItemId)}";

    /// <summary>
    /// The lines that take a lot below 0 where it comes from, where the shop allows it: the warning that goes before the
    /// question (StockRules.BelowZeroWarning), empty where nothing does or the shop doesn't allow it, as the server then
    /// refuses the posting anyway (docs/adr/0022). Lines on one lot at one place count together.
    /// </summary>
    private string BelowZeroWarning()
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var below = Lines
            .Where(l => l is { IsBlank: false, Lot: not null })
            .GroupBy(l => (l.Lot!.LotId, l.Lot!.LocationId, l.Lot!.Sublocation))
            .Select(g => (Lot: g.First().Lot!, Taking: g.Sum(l => l.Quantity ?? 0m)))
            .Where(p => p.Taking > p.Lot.Quantity)
            .Select(p => StockRules.BelowZeroLine(
                Choices.Items.FirstOrDefault(i => i.Id == p.Lot.ItemId)?.Name ?? "?",
                p.Lot.LotNumber,
                p.Lot.Sublocation.Length == 0 ? p.Lot.Location : $"{p.Lot.Location}/{p.Lot.Sublocation}",
                p.Lot.Quantity,
                p.Taking,
                UnitOf(p.Lot.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    /// <summary>The standard unit of an item, as the lines' quantities are typed in.</summary>
    public string UnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    public void Pick(StockTransferSummary found)
    {
        if (found.Id != SelectedId || EditingId != found.Id)
        {
            SelectedId = found.Id;
            AreDetailsReady = false;
            _picks.OnNext(found);
        }
    }

    private async Task LoadDetailsAsync(StockTransferSummary? found, CancellationToken cancellationToken)
    {
        if (found is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(found.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(StockTransferDetail detail)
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
            Show(new StockTransferFormSnapshot(
                detail.Id, detail.TransferredOn, detail.Remarks ?? string.Empty,
                [.. detail.Lines.Select(l => new StockTransferLineSnapshot(
                    l.ItemId, l.LotId, l.LotNumber, l.ExpiryDate, l.FromLocationId, l.FromSublocation, l.ToLocationId, l.ToSublocation, l.Quantity,
                    Choices.Items.FirstOrDefault(i => i.Id == l.ItemId)?.StandardUnitId))]));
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
            Show(new StockTransferFormSnapshot(0, _view.Today, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void Show(StockTransferFormSnapshot s)
    {
        EditingId = s.EditingId;
        _transferredOn = s.TransferredOn;
        RaisePropertyChanged(nameof(TransferredOnValue));
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(new StockTransferLineRow
            {
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Lot = LotOf(line),
                To = Choices.Locations.FirstOrDefault(l => l.Id == line.ToLocationId),
                ToSublocation = line.ToSublocation,
                Quantity = line.Quantity,
                TypedInUnitId = line.TypedInUnitId,
            }));
        }

        SelectedLine = null;
    }

    // The lot at its place as the choices have it; one with no stock left there (a posted transfer's) as the line had it.
    private LotAtPlace? LotOf(StockTransferLineSnapshot line) =>
        line.LotId is not { } lotId ? null
        : Choices.Lots.FirstOrDefault(l => l.LotId == lotId && l.LocationId == line.LocationId && string.Equals(l.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))
            ?? new LotAtPlace(
                line.ItemId ?? 0, lotId, line.LotNumber ?? "Lot", line.ExpiryDate, _transferredOn, line.LocationId ?? 0,
                Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "its place", line.Sublocation ?? string.Empty, 0m);

    private StockTransferLineRow Watched(StockTransferLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    public StockTransferFormSnapshot Snapshot() => CaptureSnapshot();

    protected override StockTransferFormSnapshot CaptureSnapshot() =>
        new(EditingId, _transferredOn, Remarks, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(StockTransferFormSnapshot snapshot, StockTransferFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && !IsPosted;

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

    private StockTransferSaveRequest Request() => new(
        new StockTransferDetail(
            EditingId, null, ReceiptStatus.Draft, _transferredOn, Remarks.Trim(), null, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => new StockTransferLineDetail(
                l.Item?.Id ?? 0, l.Lot?.LotId ?? 0, l.Lot?.LocationId ?? 0, l.Lot?.Sublocation ?? string.Empty, l.To?.Id ?? 0, l.ToSublocation.Trim(), l.Quantity ?? 0m,
                TypedInUnitId: l.TypedInUnitId))]),
        SavedVersionToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady || IsPosted)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = "The draft transfer is saved.";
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
        From = From is { } f ? Choices.Locations.FirstOrDefault(x => x.Id == f.Id) : null;
        To = To is { } t ? Choices.Locations.FirstOrDefault(x => x.Id == t.Id) : null;
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.To = row.To is { } to ? Choices.Locations.FirstOrDefault(x => x.Id == to.Id) : null;
            if (row.Lot is { } lot)
            {
                row.Lot = LotOf(new StockTransferLineSnapshot(lot.ItemId, lot.LotId, lot.LotNumber, lot.ExpiryDate, lot.LocationId, lot.Sublocation, null, string.Empty, null));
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

/// <summary>The Transfers view: the transfers in a list by step (Drafts, Posted) beside a tab for each one open.</summary>
public sealed class StockTransfersState : RecordViewState<StockTransferForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string PostedFolder = "Posted";

    private readonly IStockTransferQueries _queries;
    private readonly IStockTransferEditor _editor;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    private readonly IStockControlQueries _choices;

    public StockTransfersState(IStockTransferQueries queries, IStockTransferEditor editor, IStockControlQueries choices, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _choices = choices;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, new FormTree([DraftsFolder, PostedFolder], new HashSet<string> { DraftsFolder, PostedFolder }), "New transfer", DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public IReadOnlyList<StockTransferSummary> Summaries { get; private set; } = [];

    public StockControlChoices Choices { get; private set; } = StockControlChoices.Empty;

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override StockTransferForm NewForm() => new(this, _queries, _editor, _logger);

    private static FormListEntry EntryOf(StockTransferSummary r) => new(
        r.Id,
        r.Number ?? "Draft",
        r.Remarks is { Length: > 0 } remarks ? $"{r.TransferredOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {remarks}" : r.TransferredOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
        r.Status == ReceiptStatus.Draft ? DraftsFolder : PostedFolder,
        $"{r.TransferredOn:yyyy-MM-dd}/{r.Number}/{r.Id:D9}",
        r.UpdatedAt,
        r.Status == ReceiptStatus.Draft);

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

    internal Task DeleteAsync(int id, StockTransferForm? asker) =>
        DeleteRecordAsync(id, asker, "Delete this draft transfer? This can't be undone.", () => _editor.DeleteAsync(id, CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
