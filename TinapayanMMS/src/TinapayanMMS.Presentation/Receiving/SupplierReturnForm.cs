using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Receiving;

/// <summary>A return's line, typed straight into its table: the item, one of its lots with stock at its place, how much goes back.</summary>
public sealed class SupplierReturnLineRow : ObservableRow
{
    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item
    {
        get => _item;
        set
        {
            if (RaiseAndSetIfChanged(ref _item, value) && Lot is { } lot && lot.ItemId != value?.Id)
            {
                Lot = null;
            }
        }
    }

    private LotAtPlace? _lot;

    public LotAtPlace? Lot { get => _lot; set => RaiseAndSetIfChanged(ref _lot, value); }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    public bool IsBlank => Item is null && Lot is null && Quantity is null;

    public SupplierReturnLineSnapshot ToSnapshot() => new(Item?.Id, Lot?.LotId, Lot?.LocationId, Lot?.Sublocation, Quantity);
}

public sealed record SupplierReturnLineSnapshot(int? ItemId, int? LotId, int? LocationId, string? Sublocation, decimal? Quantity);

public sealed record SupplierReturnFormSnapshot(int EditingId, DateOnly ReturnedOn, int? SupplierId, string Reason, IReadOnlyList<SupplierReturnLineSnapshot> Lines)
    : IFormSnapshot<SupplierReturnFormSnapshot>
{
    private static readonly SupplierReturnLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(SupplierReturnFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Returns to Supplier view: a return's form with its own undo, its lines typed straight into a table, each a
/// lot with stock at its place. Save keeps a draft; Post numbers it (RTV) and takes its lines out of stock; it only shows
/// after (docs/adr/0024).
/// </summary>
public sealed class SupplierReturnForm : RecordScreenState<SupplierReturnFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    public const string PostQuestion = "Post this return? Its lines leave stock, and it can't be changed after.";

    private readonly SupplierReturnsState _view;
    private readonly ISupplierReturnQueries _queries;
    private readonly ISupplierReturnEditor _editor;
    private readonly BehaviorSubject<SupplierReturnSummary?> _picks = new(null);
    private SupplierReturnDetail? _saved;

    internal SupplierReturnForm(SupplierReturnsState view, ISupplierReturnQueries queries, ISupplierReturnEditor editor, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        NewLine = () => Watched(new SupplierReturnLineRow());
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

    public SupplierReturnChoices Choices => _view.Choices;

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

    /// <summary>The purchase order whose goods went back, on its Return tab (docs/adr/0027); none for stock bought without one.</summary>
    public int? PurchaseOrderId => _saved?.PurchaseOrderId;

    public string? OrderNumber => _saved?.PurchaseOrderNumber;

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

    private Choice? _supplier;

    public Choice? Supplier { get => _supplier; set => RaiseAndSetIfChanged(ref _supplier, value); }

    private string _reason = string.Empty;

    public string Reason { get => _reason; set => RaiseAndSetIfChanged(ref _reason, value ?? string.Empty); }

    public ObservableCollection<SupplierReturnLineRow> Lines { get; } = [];

    public Func<SupplierReturnLineRow> NewLine { get; }

    private SupplierReturnLineRow? _selectedLine;

    public SupplierReturnLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    public IEnumerable<ReceivingItemChoice> ItemsFor(SupplierReturnLineRow row) =>
        Choices.Items.Where(i => i.Id == row.Item?.Id || Choices.Lots.Any(l => l.ItemId == i.Id));

    /// <summary>The line's item's lots with stock, each at its place; the line's own lot too, on a posted return.</summary>
    public IEnumerable<LotAtPlace> LotsFor(SupplierReturnLineRow row) => row.Item is not { } item
        ? []
        : Choices.Lots.Where(l => l.ItemId == item.Id).Concat(row.Lot is { } own && !Choices.Lots.Contains(own) ? [own] : []);

    /// <summary>A lot as the picker shows it: "L1 · Warehouse/A1 · 50 kg".</summary>
    public string LotText(LotAtPlace lot) =>
        $"{lot.LotNumber} · {(lot.Sublocation.Length == 0 ? lot.Location : $"{lot.Location}/{lot.Sublocation}")} · {lot.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitOf(lot.ItemId)}";

    /// <summary>The standard unit of an item, as the lines' quantities are typed in.</summary>
    public string UnitOf(int? itemId) =>
        Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    public void Pick(SupplierReturnSummary found)
    {
        if (found.Id != SelectedId || EditingId != found.Id)
        {
            SelectedId = found.Id;
            AreDetailsReady = false;
            _picks.OnNext(found);
        }
    }

    private async Task LoadDetailsAsync(SupplierReturnSummary? found, CancellationToken cancellationToken)
    {
        if (found is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(found.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(SupplierReturnDetail detail)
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
            Show(new SupplierReturnFormSnapshot(
                detail.Id, detail.ReturnedOn, detail.SupplierId, detail.Reason ?? string.Empty,
                [.. detail.Lines.Select(l => new SupplierReturnLineSnapshot(l.ItemId, l.LotId, l.LocationId, l.Sublocation, l.Quantity))]));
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
            Show(new SupplierReturnFormSnapshot(0, _view.Today, null, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void Show(SupplierReturnFormSnapshot s)
    {
        EditingId = s.EditingId;
        _returnedOn = s.ReturnedOn;
        RaisePropertyChanged(nameof(ReturnedOnValue));
        Supplier = Choices.Suppliers.FirstOrDefault(c => c.Id == s.SupplierId);
        RaisePropertyChanged(nameof(PurchaseOrderId));
        RaisePropertyChanged(nameof(OrderNumber));
        Reason = s.Reason;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(new SupplierReturnLineRow
            {
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Lot = LotOf(line),
                Quantity = line.Quantity,
            }));
        }

        SelectedLine = null;
    }

    // The lot at its place as the choices have it; one with no stock left (a posted return's) as the line had it.
    private LotAtPlace? LotOf(SupplierReturnLineSnapshot line) =>
        line.LotId is not { } lotId ? null
        : Choices.Lots.FirstOrDefault(l => l.LotId == lotId && l.LocationId == line.LocationId && string.Equals(l.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))
            ?? new LotAtPlace(line.ItemId ?? 0, lotId, "Lot", null, _returnedOn, line.LocationId ?? 0, "its place", line.Sublocation ?? string.Empty, 0m);

    private SupplierReturnLineRow Watched(SupplierReturnLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    public SupplierReturnFormSnapshot Snapshot() => CaptureSnapshot();

    protected override SupplierReturnFormSnapshot CaptureSnapshot() =>
        new(EditingId, _returnedOn, Supplier?.Id, Reason, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(SupplierReturnFormSnapshot snapshot, SupplierReturnFormSnapshot? settledThen)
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

    private SupplierReturnSaveRequest Request() => new(
        new SupplierReturnDetail(
            EditingId, null, ReceiptStatus.Draft, _returnedOn, Supplier?.Id ?? 0, Reason.Trim(), null, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => new SupplierReturnLineDetail(l.Item?.Id ?? 0, l.Lot?.LotId ?? 0, l.Lot?.LocationId ?? 0, l.Lot?.Sublocation ?? string.Empty, l.Quantity ?? 0m))]),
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
        Supplier = Supplier is { } s ? Choices.Suppliers.FirstOrDefault(x => x.Id == s.Id) : null;
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            if (row.Lot is { } lot)
            {
                row.Lot = LotOf(new SupplierReturnLineSnapshot(lot.ItemId, lot.LotId, lot.LocationId, lot.Sublocation, null));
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

/// <summary>The Returns to Supplier view: the returns in a list by step (Drafts, Posted) beside a tab for each one open.</summary>
public sealed class SupplierReturnsState : RecordViewState<SupplierReturnForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string PostedFolder = "Posted";

    private readonly ISupplierReturnQueries _queries;
    private readonly ISupplierReturnEditor _editor;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public SupplierReturnsState(ISupplierReturnQueries queries, ISupplierReturnEditor editor, TimeProvider clock, ILogger logger)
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

    public IReadOnlyList<SupplierReturnSummary> Summaries { get; private set; } = [];

    public SupplierReturnChoices Choices { get; private set; } = new([], [], [], []);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override SupplierReturnForm NewForm() => new(this, _queries, _editor, _logger);

    private static FormListEntry EntryOf(SupplierReturnSummary r) => new(
        r.Id,
        r.Number ?? "Draft",
        $"{r.ReturnedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {r.Supplier}",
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

    internal Task DeleteAsync(int id, SupplierReturnForm? asker) =>
        DeleteRecordAsync(id, asker, "Delete this draft return? This can't be undone.", () => _editor.DeleteAsync(id, CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
