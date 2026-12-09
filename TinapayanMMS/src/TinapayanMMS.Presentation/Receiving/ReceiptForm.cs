using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Subjects;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Receiving;

/// <summary>
/// One tab of the Receiving view (ReceivingState): a receiving report's form, a draft or posted, with its own undo
/// (RecordScreenState). Its lines are typed straight into a table, as TinapayanRMS's are; picking a line's item starts it
/// in the item's purchasing unit, at its default place, its expiry suggested from its shelf life. Save keeps a draft; Post
/// numbers it and brings its accepted lines into stock, after which it only shows (docs/adr/0024).
/// </summary>
public sealed class ReceiptForm : RecordScreenState<ReceiptFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    public const string PostQuestion = "Post this receipt? Its accepted lines come into stock, and it can't be changed after.";

    private readonly ReceivingState _view;
    private readonly IReceiptQueries _queries;
    private readonly IReceiptEditor _editor;
    private readonly BehaviorSubject<ReceiptSummary?> _picks = new(null);
    private ReceiptDetail? _saved;

    internal ReceiptForm(ReceivingState view, IReceiptQueries queries, IReceiptEditor editor, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        NewLine = () => Watched(new ReceiptLineRow());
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
        FillFromOrderCommand = ScreenCommand.Of(() => AsUndoStep(FillFromOrder), () => PurchaseOrder is not null && !IsPosted && AreDetailsReady);
    }

    public ReceivingChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand PostCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>Fill from Order: a line for each of the purchase order's items still to come, in its unit, what's left of it.</summary>
    public ScreenCommand FillFromOrderCommand { get; }

    private OpenPurchaseOrder? _purchaseOrder;

    /// <summary>The placed purchase order it's received against; none for a delivery with none. Picking one picks its supplier.</summary>
    public OpenPurchaseOrder? PurchaseOrder
    {
        get => _purchaseOrder;
        set
        {
            if (RaiseAndSetIfChanged(ref _purchaseOrder, value) && value is not null && !IsBusyApplying)
            {
                Supplier = Choices.Suppliers.FirstOrDefault(s => s.Id == value.SupplierId);
            }
        }
    }

    /// <summary>The placed orders the receipt can be against: its supplier's, or any while none is picked.</summary>
    public IEnumerable<OpenPurchaseOrder> OpenOrders => Choices.OpenOrders.Where(o => Supplier is null || o.SupplierId == Supplier.Id || o.Id == PurchaseOrder?.Id);

    /// <summary>The purchase order's number the receipt was saved against, for a posted one whose order is no longer open.</summary>
    public string? OrderNumber => PurchaseOrder?.Number ?? _saved?.PurchaseOrderNumber;

    private void FillFromOrder()
    {
        if (PurchaseOrder is not { } order)
        {
            return;
        }

        foreach (var line in order.Lines.Where(l => Lines.All(r => r.OrderLineId != l.LineId)))
        {
            if (Choices.Items.FirstOrDefault(i => i.Id == line.ItemId) is not { } item)
            {
                continue;
            }

            var row = Watched(new ReceiptLineRow());
            row.Item = item;
            row.Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId);
            row.Quantity = line.Remaining;
            row.OrderLineId = line.LineId;
            Lines.Add(row);
        }
    }

    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? (EditingId == 0 ? "New receipt" : "Draft receipt");

    private int? _selectedId;

    /// <summary>The saved receipt the form is about; null for a new one.</summary>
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

    /// <summary>Posted: it only shows.</summary>
    public bool IsPosted => _saved?.Status == ReceiptStatus.Posted;

    public string? Number => _saved?.Number;

    public string? PostedText => _saved is { PostedAt: { } at, PostedBy: var by }
        ? $"{at.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture)} by {by}"
        : null;

    private DateOnly _receivedOn;

    public DateOnly ReceivedOn
    {
        get => _receivedOn;
        set
        {
            if (RaiseAndSetIfChanged(ref _receivedOn, value))
            {
                RaisePropertyChanged(nameof(ReceivedOnValue));
            }
        }
    }

    /// <summary>ReceivedOn as the date field binds it.</summary>
    public DateOnly? ReceivedOnValue
    {
        get => ReceivedOn;
        set
        {
            if (value is { } day)
            {
                ReceivedOn = day;
            }
        }
    }

    private Choice? _supplier;

    public Choice? Supplier { get => _supplier; set => RaiseAndSetIfChanged(ref _supplier, value); }

    private string _reference = string.Empty;

    public string Reference { get => _reference; set => RaiseAndSetIfChanged(ref _reference, value ?? string.Empty); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<ReceiptLineRow> Lines { get; } = [];

    /// <summary>Makes the row the lines table's add row types into.</summary>
    public Func<ReceiptLineRow> NewLine { get; }

    private ReceiptLineRow? _selectedLine;

    public ReceiptLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    /// <summary>The units a line's item is counted in: standard, purchasing, issuing.</summary>
    public IReadOnlyList<UnitOfMeasureDetail> UnitsFor(ReceiptLineRow row) => row.Item is not { } item
        ? []
        : [.. new int?[] { item.PurchasingUnitId, item.StandardUnitId, item.IssuingUnitId }.OfType<int>().Distinct()
            .Select(id => Choices.Units.FirstOrDefault(u => u.Id == id)).OfType<UnitOfMeasureDetail>()];

    /// <summary>What a line comes to in its item's standard unit: "75 kg".</summary>
    public string StandardTextOf(ReceiptLineRow row) =>
        row is { Quantity: { } quantity, Factor: { } factor, Item: { } item } && Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId) is { } unit
            ? $"{UnitConversionRules.ToStandard(quantity, factor).ToString("#,0.####", CultureInfo.CurrentCulture)} {unit.Abbreviation}"
            : string.Empty;

    /// <summary>The items a line can pick: the active ones, and the line's own.</summary>
    public IEnumerable<ReceivingItemChoice> ItemsFor(ReceiptLineRow row) => Choices.Items.Where(i => i.IsActive || i.Id == row.Item?.Id);

    /// <summary>The user picks a receipt in the list: read into the form, unless it's the one showing.</summary>
    public void Pick(ReceiptSummary receipt)
    {
        if (receipt.Id != SelectedId || EditingId != receipt.Id)
        {
            SelectedId = receipt.Id;
            AreDetailsReady = false;
            _picks.OnNext(receipt);
        }
    }

    private async Task LoadDetailsAsync(ReceiptSummary? receipt, CancellationToken cancellationToken)
    {
        if (receipt is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(receipt.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(ReceiptDetail detail)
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
        RaiseSavedChanged();
    }

    private void RaiseSavedChanged()
    {
        RaisePropertyChanged(nameof(IsPosted));
        RaisePropertyChanged(nameof(Number));
        RaisePropertyChanged(nameof(PostedText));
        RaisePropertyChanged(nameof(TabTitle));
    }

    /// <summary>New, in this form: a blank receipt dated today.</summary>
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
            Show(new ReceiptFormSnapshot(0, _view.Today, null, string.Empty, string.Empty, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    private static ReceiptFormSnapshot ToSnapshot(ReceiptDetail d) => new(
        d.Id, d.ReceivedOn, d.SupplierId, d.Reference ?? string.Empty, d.Remarks ?? string.Empty,
        [.. d.Lines.Select(l => new ReceiptLineSnapshot(
            l.ItemId, l.UnitId, l.Quantity, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Temperature, l.IsRejected, l.RejectReason ?? string.Empty, l.PurchaseOrderLineId))],
        d.PurchaseOrderId);

    private void Show(ReceiptFormSnapshot s)
    {
        EditingId = s.EditingId;
        ReceivedOn = s.ReceivedOn;
        Supplier = Choices.Suppliers.FirstOrDefault(c => c.Id == s.SupplierId);
        _purchaseOrder = Choices.OpenOrders.FirstOrDefault(o => o.Id == s.PurchaseOrderId);
        RaisePropertyChanged(nameof(PurchaseOrder));
        RaisePropertyChanged(nameof(OrderNumber));
        Reference = s.Reference;
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            var row = new ReceiptLineRow
            {
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                LotNumber = line.LotNumber,
                ExpiryDate = line.ExpiryDate,
                Location = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId),
                Sublocation = line.Sublocation,
                Temperature = line.Temperature,
                IsRejected = line.IsRejected,
                RejectReason = line.RejectReason,
                OrderLineId = line.OrderLineId,
            };
            Lines.Add(Watched(row));
        }

        SelectedLine = null;
    }

    // A row's changes reach Save; picking its item fills in what it starts with, as the user's own step.
    private ReceiptLineRow Watched(ReceiptLineRow row)
    {
        row.PropertyChanged += (_, e) => OnLineChanged(row, e);
        return row;
    }

    private void OnLineChanged(ReceiptLineRow row, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReceiptLineRow.Item) && !IsBusyApplying && row.Item is { } item)
        {
            TakeItemDefaults(row, item);
        }

        History.RefreshDirty();
    }

    /// <summary>
    /// A line's item picked: its purchasing unit (or standard), its default place (else the user's starting location), its
    /// expiry from its shelf life.
    /// </summary>
    internal void TakeItemDefaults(ReceiptLineRow row, ReceivingItemChoice item)
    {
        row.Unit = Choices.Units.FirstOrDefault(u => u.Id == (item.PurchasingUnitId ?? item.StandardUnitId));
        if (Choices.Locations.FirstOrDefault(l => l.Id == item.DefaultLocationId) is { } place)
        {
            (row.Location, row.Sublocation) = (place, item.DefaultSublocation);
        }
        else
        {
            row.Location ??= _view.User.StartingLocation(Choices.Locations);
        }

        row.ExpiryDate = item.TracksExpiry ? StockRules.SuggestedExpiry(ReceivedOn, item.ShelfLifeDays) : null;
    }

    /// <summary>The form as an undo step would hold it now.</summary>
    public ReceiptFormSnapshot Snapshot() => CaptureSnapshot();

    protected override ReceiptFormSnapshot CaptureSnapshot() =>
        new(EditingId, ReceivedOn, Supplier?.Id, Reference, Remarks, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())], PurchaseOrder?.Id);

    protected override void RestoreSnapshot(ReceiptFormSnapshot snapshot, ReceiptFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && !IsPosted;

    protected override string UnsavedChangesName => _saved?.Number ?? "the new receipt";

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

    private ReceiptSaveRequest Request() => new(
        new ReceiptDetail(
            EditingId, null, ReceiptStatus.Draft, ReceivedOn, Supplier?.Id ?? 0, Kept(Reference), Kept(Remarks), null, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => new ReceiptLineDetail(
                l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, l.LotNumber.Trim(), l.ExpiryDate, l.Location?.Id ?? 0, l.Sublocation.Trim(), l.Temperature,
                l.IsRejected, l.IsRejected ? Kept(l.RejectReason) : null, PurchaseOrderLineId: PurchaseOrder is null ? null : l.OrderLineId))],
            PurchaseOrder?.Id),
        SavedVersionToSend);

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private async Task SaveAsync()
    {
        if (!AreDetailsReady || IsPosted)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = "The draft receipt is saved.";
    }

    private async Task PostAsync()
    {
        var id = await _editor.PostAsync(Request(), CancellationToken.None);
        await ShowSavedAsync(id);
        SuccessMessage = $"{_saved?.Number} is posted.";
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

    /// <summary>The view's load merges in: the picks pointed at their fresh copies, what's typed left as it is.</summary>
    internal void TakeLoad(Load load)
    {
        Supplier = Supplier is { } s ? Choices.Suppliers.FirstOrDefault(x => x.Id == s.Id) : null;
        _purchaseOrder = PurchaseOrder is { } o ? Choices.OpenOrders.FirstOrDefault(x => x.Id == o.Id) : null;
        RaisePropertyChanged(nameof(PurchaseOrder));
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Unit = row.Unit is { } u ? Choices.Units.FirstOrDefault(x => x.Id == u.Id) : null;
            row.Location = row.Location is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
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

    protected override int? FindRecordByName(string text) => _view.Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.Summaries.FirstOrDefault(r => r.Id == id) is not { } receipt)
        {
            return false;
        }

        Pick(receipt);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
