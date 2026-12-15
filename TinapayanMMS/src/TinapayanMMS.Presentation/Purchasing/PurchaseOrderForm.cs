using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// One tab of the Purchase Orders view: a purchase order's form with its own undo (RecordScreenState), its lines typed
/// straight into a table as TinapayanRMS's are. What it lets the user do follows its step and their rights (docs/adr/0024):
/// a draft or declined one is typed into and submitted; a submitted one is approved or declined by someone else with the
/// Approve right; an approved one's prices confirmed (one above the approved price sends it back) and it's placed; a placed
/// one completed (asking why while some is still to come), and a completed one reopened; one nothing has come against
/// cancelled. A reason is asked for (AskReason) where a step needs one.
/// Each line has its discount and VAT, and the order its Subtotal, Discount, VAT and Total (docs/adr/0027); Copy starts a
/// new order like it.
/// </summary>
public sealed partial class PurchaseOrderForm : RecordScreenState<PurchaseOrderFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private static readonly string[] SavedProperties =
    [
        nameof(Status), nameof(StatusText), nameof(Number), nameof(Reason), nameof(RaisedText), nameof(TabTitle),
        nameof(CanEditLines), nameof(CanEditPrices), nameof(TaxRate), nameof(Totals),
        nameof(ShowsReceived), nameof(ShowsReceiveTab), nameof(ReceiveNotYetText), nameof(CanReceive), nameof(ReceiveTabText), nameof(Received), nameof(ShowsReturnTab), nameof(CanReturn),
        nameof(Returned), nameof(ReturnLotChoices),
    ];

    private readonly PurchaseOrdersState _view;
    private readonly IPurchaseOrderQueries _queries;
    private readonly IPurchaseOrderEditor _editor;
    private readonly IPurchaseOrderStockEditor _stock;
    private readonly CurrentUserState _user;
    private readonly BehaviorSubject<PurchaseOrderSummary?> _picks = new(null);
    private PurchaseOrderDetail? _saved;

    internal PurchaseOrderForm(
        PurchaseOrdersState view, IPurchaseOrderQueries queries, IPurchaseOrderEditor editor, IPurchaseOrderStockEditor stock, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        _stock = stock;
        _user = user;
        NewLine = () => Watched(new PurchaseOrderLineRow { IsTaxable = IsSupplierTaxed });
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

        InitReceive();
        InitReturn();
        SaveCommand = new ScreenCommand(
            () => RunSaveAsync(SaveAsync), () => (History.IsDirty || IsUnnumbered) && AreDetailsReady && (CanEditPrices || CanReceive || CanReturn));
        (CompleteCommand, ReopenCommand) = CompletionCommands();
        CancelOrderCommand = new ScreenCommand(
            () => AskedAsync("Cancel Order", "Why is it cancelled?", reason => StepAsync(_editor.CancelAsync, reason, "cancelled")),
            () => !History.IsDirty && CanCancel);
        CopyCommand = ScreenCommand.Of(() => _view.StartCopyOf(Snapshot()), () => AreDetailsReady && EditingId != 0 && _user.CanEdit(AccessArea.PurchaseOrders));
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && CanEdit && (Number is null || (_user.IsAdministrator && NothingHasCome)));
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && CanEditLines);
    }

    public PurchasingChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    /// <summary>Save: a new order is numbered and open, goods able to come against it (docs/adr/0041).</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Complete Order: ends a placed order, asking why while some of it is still to come.</summary>
    public ScreenCommand CompleteCommand { get; }

    /// <summary>Reopen: a completed order takes goods again.</summary>
    public ScreenCommand ReopenCommand { get; }

    public ScreenCommand CancelOrderCommand { get; }

    /// <summary>Copy: a new order with this one's supplier, place and lines, dated today.</summary>
    public ScreenCommand CopyCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>A step's reason, asked of the page; null when the user thinks better of it.</summary>
    public Interaction<TextPromptRequest, string?> AskReason { get; } = new();

    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? (EditingId == 0 ? "New order" : "Draft order");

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

    /// <summary>Its step: a new order is open as it's saved.</summary>
    public PurchaseOrderStatus Status => _saved?.Status ?? PurchaseOrderStatus.Placed;

    public string? Number => _saved?.Number;

    /// <summary>The step, in words: "Partly received".</summary>
    public string StatusText => PurchaseOrdersState.StepText(Status, AllIn);

    public string? Reason => _saved?.Reason;

    public string? RaisedText => _saved?.CreatedBy;

    /// <summary>Whether the signed-in user has Purchase Orders' Edit right.</summary>
    public bool CanEdit => _user.CanEdit(AccessArea.PurchaseOrders);

    /// <summary>
    /// Its lines, supplier and dates can be typed into: a new order, or an open one no receipt has been posted against, for
    /// someone with Edit.
    /// </summary>
    public bool CanEditLines => CanEdit && (EditingId == 0 || PurchaseOrderRules.CanEditLines(Status, Received.Count > 0));

    /// <summary>Its prices, discounts, expected day, place and remarks can be typed into: a new or open order.</summary>
    public bool CanEditPrices => CanEdit && (EditingId == 0 || PurchaseOrderRules.CanEditPrices(Status));

    /// <summary>It can be cancelled: open, nothing come against it, for someone with Edit.</summary>
    public bool CanCancel => CanEdit && EditingId != 0 && PurchaseOrderRules.CanCancel(Status) && Lines.All(l => l.Received == 0m);

    // An order saved as a draft before orders were numbered on their first save: it reads as open, with no number yet.
    private bool IsUnnumbered => EditingId != 0 && _saved is { Number: null };

    // Whether the order's own part, its header and lines, differs from the one saved: a new order's always does, and one
    // not yet numbered, which Save numbers typed into or not. Receive and Return post over the order as saved, so they wait.
    private bool OrderChanged => _saved is not { } saved || saved.Number is null || !(CaptureSnapshot() with { Receive = null, Return = null }).ShowsSameAs(ToSnapshot(saved));

    private DateOnly _orderedOn;

    /// <summary>The day it's ordered, as the date field binds it.</summary>
    public DateOnly? OrderedOnValue
    {
        get => _orderedOn;
        set
        {
            if (value is { } day && day != _orderedOn)
            {
                _orderedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private Choice? _supplier;

    /// <summary>The supplier; another picked sets each line's VAT as they're registered or not.</summary>
    public Choice? Supplier
    {
        get => _supplier;
        set
        {
            if (RaiseAndSetIfChanged(ref _supplier, value) && !IsBusyApplying)
            {
                foreach (var row in Lines)
                {
                    row.IsTaxable = IsSupplierTaxed;
                }
            }
        }
    }

    /// <summary>Whether the supplier picked is registered for VAT, which a new line is taxed as.</summary>
    public bool IsSupplierTaxed => Supplier is { } s && Choices.VatRegisteredSupplierIds.Contains(s.Id);

    private LocationDetail? _location;

    // An item being picked sets its line's unit: that's not a switch of units to rescale the price by.
    private bool _pickingItem;

    /// <summary>Where its goods are received into: the user's own location to start with.</summary>
    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

    public IEnumerable<LocationDetail> LocationChoices => Choices.Locations.Where(l => l.IsActive || l.Id == Location?.Id);

    private string _supplierReference = string.Empty;

    /// <summary>The supplier's own number for it: their quotation or order number.</summary>
    public string SupplierReference { get => _supplierReference; set => RaiseAndSetIfChanged(ref _supplierReference, value ?? string.Empty); }

    private DateOnly? _expectedOn;

    public DateOnly? ExpectedOn { get => _expectedOn; set => RaiseAndSetIfChanged(ref _expectedOn, value); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<PurchaseOrderLineRow> Lines { get; } = [];

    public Func<PurchaseOrderLineRow> NewLine { get; }

    private PurchaseOrderLineRow? _selectedLine;

    public PurchaseOrderLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    /// <summary>The VAT rate it's charged: Settings → Stock and Purchasing' while its lines can change, then the one it kept.</summary>
    public decimal TaxRate => _saved is { } saved && !PurchaseOrderRules.CanEditLines(saved.Status, Received.Count > 0) ? saved.TaxRate : Choices.TaxRate;

    /// <summary>Its Subtotal, Discount, VAT and Total as typed.</summary>
    public OrderTotals Totals => PurchaseOrderTotals.Of(Lines.Where(l => !l.IsBlank).Select(l => l.Priced), TaxRate);

    /// <summary>The order's total as typed, with its discounts and VAT.</summary>
    public decimal Total => Totals.Total;

    /// <summary>The VAT tile's label: "VAT 12%".</summary>
    public string TaxText => $"VAT {TaxRate.ToString("0.##", CultureInfo.CurrentCulture)}%";

    /// <summary>The supplier's own code for a line's item, from their catalog.</summary>
    public string SupplierCodeOf(PurchaseOrderLineRow row) =>
        Supplier is { } supplier && row.Item is { } item
            ? Choices.Prices.FirstOrDefault(p => p.SupplierId == supplier.Id && p.ItemId == item.Id)?.SupplierCode ?? string.Empty
            : string.Empty;

    public IReadOnlyList<UnitOfMeasureDetail> UnitsFor(PurchaseOrderLineRow row) => row.Item is not { } item
        ? []
        : [.. new int?[] { item.PurchasingUnitId, item.StandardUnitId, item.IssuingUnitId }.OfType<int>().Distinct()
            .Select(id => Choices.Units.FirstOrDefault(u => u.Id == id)).OfType<UnitOfMeasureDetail>()];

    public IEnumerable<ReceivingItemChoice> ItemsFor(PurchaseOrderLineRow row) => Choices.Items.Where(i => i.IsActive || i.Id == row.Item?.Id);

    /// <summary>Goods can have come against it: placed, or since.</summary>
    public bool ShowsReceived => PurchaseOrderRules.HasBeenPlaced(Status);

    /// <summary>What's come in against a line, in its own unit: "3 of 4".</summary>
    public string ReceivedTextOf(PurchaseOrderLineRow row) =>
        ShowsReceived
        && row is { Item: { } item, Unit: { } unit } && ReceiptLineRow.FactorOf(item, unit.Id) is > 0m and var factor
            ? $"{(row.Received / factor).ToString("#,0.####", CultureInfo.CurrentCulture)} of {row.Quantity?.ToString("#,0.####", CultureInfo.CurrentCulture)}{BackTextOf(row, factor)}"
            : string.Empty;

    public void Pick(PurchaseOrderSummary order)
    {
        if (order.Id != SelectedId || EditingId != order.Id)
        {
            SelectedId = order.Id;
            AreDetailsReady = false;
            _picks.OnNext(order);
        }
    }

    private async Task LoadDetailsAsync(PurchaseOrderSummary? order, CancellationToken cancellationToken)
    {
        if (order is null)
        {
            return;
        }

        var (detail, stock) = await FetchAsync(order.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail, stock);
    }

    // The order, and what's come against it once it's placed.
    private async Task<(PurchaseOrderDetail Detail, PurchaseOrderStock? Stock)> FetchAsync(int id, CancellationToken cancellationToken)
    {
        var detail = await _queries.GetAsync(id, cancellationToken);
        return (detail, PurchaseOrderRules.HasBeenPlaced(detail.Status) ? await _stock.GetAsync(id, cancellationToken) : null);
    }

    private void LoadIntoForm(PurchaseOrderDetail detail, PurchaseOrderStock? stock)
    {
        if (detail.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = detail;
        TakeStock(stock);
        ApplyRestore(() =>
        {
            EditingId = detail.Id;
            SavedVersion = detail.UpdatedAt;
            Show(ToSnapshot(detail) with { Receive = ReceiveSnapshotOf(detail, stock), Return = ReturnSnapshotOf(stock) }, detail.Lines);
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaiseSavedChanged();
    }

    private void RaiseSavedChanged()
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
            Show(new PurchaseOrderFormSnapshot(0, _view.Today, null, null, string.Empty, [], _user.StartingLocation(Choices.Locations)?.Id), []);
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    /// <summary>Copy: a new draft like <paramref name="copy"/>, dated today with no expected day or reference; unsaved.</summary>
    internal void StartCopyOf(PurchaseOrderFormSnapshot copy)
    {
        StartNew();
        ApplyRestore(() => Show(
            copy with
            {
                EditingId = 0, OrderedOn = _view.Today, ExpectedOn = null, SupplierReference = string.Empty, Lines = [.. copy.Lines.Select(l => l with { LineId = 0 })],
                Receive = null, Return = null,
            },
            []));
        History.RefreshDirty();
    }

    private static PurchaseOrderFormSnapshot ToSnapshot(PurchaseOrderDetail d) => new(
        d.Id, d.OrderedOn, d.SupplierId, d.ExpectedOn, d.Remarks ?? string.Empty,
        [.. d.Lines.Select(l => new PurchaseOrderLineSnapshot(
            l.Id, l.ItemId, l.UnitId, l.Quantity, l.UnitPrice, l.Discount == 0m ? null : l.Discount, l.IsDiscountPercent, l.IsTaxable))],
        d.LocationId, d.SupplierReference ?? string.Empty);

    private void Show(PurchaseOrderFormSnapshot s, IReadOnlyList<PurchaseOrderLineDetail> saved)
    {
        EditingId = s.EditingId;
        _orderedOn = s.OrderedOn;
        RaisePropertyChanged(nameof(OrderedOnValue));
        Supplier = Choices.Suppliers.FirstOrDefault(c => c.Id == s.SupplierId);
        ExpectedOn = s.ExpectedOn;
        Location = Choices.Locations.FirstOrDefault(l => l.Id == s.LocationId);
        SupplierReference = s.SupplierReference;
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            Lines.Add(Watched(new PurchaseOrderLineRow
            {
                LineId = line.LineId,
                Received = line.LineId == 0 ? 0m : saved.FirstOrDefault(l => l.Id == line.LineId)?.ReceivedStandardQuantity ?? 0m,
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                Discount = line.Discount,
                IsDiscountPercent = line.IsDiscountPercent,
                IsTaxable = line.IsTaxable,
            }));
        }

        SelectedLine = null;
        ShowReceive(s.Receive);
        ShowReturn(s.Return);
        RaiseTotalsChanged();
    }

    private void RaiseTotalsChanged()
    {
        RaisePropertyChanged(nameof(Totals));
        RaisePropertyChanged(nameof(Total));
    }

    private PurchaseOrderLineRow Watched(PurchaseOrderLineRow row)
    {
        row.PropertyChanged += (_, e) => OnLineChanged(row, e);
        return row;
    }

    // A line's item picked starts it in its purchasing unit at the supplier's last price (else the price last ordered at);
    // its unit switched rescales its price, and a discount off each unit, unless the supplier's catalog has the price.
    private void OnLineChanged(PurchaseOrderLineRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying)
        {
            if (e.PropertyName == nameof(PurchaseOrderLineRow.Item) && row.Item is { } item)
            {
                // Another item: the last one's amount off each unit doesn't carry over, and its unit isn't rescaled from.
                if (!row.IsDiscountPercent)
                {
                    row.Discount = null;
                }

                _pickingItem = true;
                try
                {
                    row.Unit = Choices.Units.FirstOrDefault(u => u.Id == (item.PurchasingUnitId ?? item.StandardUnitId));
                }
                finally
                {
                    _pickingItem = false;
                }

                row.UnitPrice = PriceFor(item, row.Unit) ?? row.UnitPrice;
            }
            else if (!_pickingItem && e.PropertyName == nameof(PurchaseOrderLineRow.Unit) && row.Item is { } picked && row.Unit is { } unit)
            {
                Rescale(row, picked, unit);
            }
        }

        RaiseTotalsChanged();
        History.RefreshDirty();
    }

    private void Rescale(PurchaseOrderLineRow row, ReceivingItemChoice item, UnitOfMeasureDetail unit)
    {
        var from = row.UnitBefore is { } before ? ReceiptLineRow.FactorOf(item, before.Id) : null;
        var to = ReceiptLineRow.FactorOf(item, unit.Id);
        if (CatalogPriceFor(item, unit) is { } catalog)
        {
            row.UnitPrice = catalog;
        }
        else if (from is { } f && to is { } t && row.UnitPrice is { } price)
        {
            row.UnitPrice = UnitConversionRules.Rescale(price, f, t);
        }

        if (from is { } fromFactor && to is { } toFactor && !row.IsDiscountPercent && row.Discount is { } off)
        {
            // Never more off than the price the catalog gave the new unit.
            var rescaled = UnitConversionRules.Rescale(off, fromFactor, toFactor);
            row.Discount = row.UnitPrice is { } newPrice && rescaled > newPrice ? newPrice : rescaled;
        }
    }

    /// <summary>
    /// A new line's price, per one of <paramref name="unit"/>: the supplier's last price for the item, else the price it was
    /// last ordered at from anyone; none without either.
    /// </summary>
    internal decimal? PriceFor(ReceivingItemChoice item, UnitOfMeasureDetail? unit) =>
        CatalogPriceFor(item, unit) ?? (unit is not null && ReceiptLineRow.FactorOf(item, unit.Id) is { } factor
            && Choices.LastPrices.FirstOrDefault(p => p.ItemId == item.Id) is { } last
                ? UnitConversionRules.Rescale(last.StandardUnitPrice, 1m, factor)
                : null);

    private decimal? CatalogPriceFor(ReceivingItemChoice item, UnitOfMeasureDetail? unit) =>
        Supplier is { } supplier && unit is not null && ReceiptLineRow.FactorOf(item, unit.Id) is { } factor
        && Choices.Prices.FirstOrDefault(p => p.SupplierId == supplier.Id && p.ItemId == item.Id) is { LastPrice: { } price } entry
            ? UnitConversionRules.Rescale(price, entry.PackFactor, factor)
            : null;

    public PurchaseOrderFormSnapshot Snapshot() => CaptureSnapshot();

    protected override PurchaseOrderFormSnapshot CaptureSnapshot() =>
        new(EditingId, _orderedOn, Supplier?.Id, ExpectedOn, Remarks, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())], Location?.Id, SupplierReference,
            CaptureReceive(), CaptureReturn());

    protected override void RestoreSnapshot(PurchaseOrderFormSnapshot snapshot, PurchaseOrderFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot, _saved?.Lines ?? []));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && (CanEditPrices || EditingId == 0 || CanReceive || CanReturn);

    protected override string UnsavedChangesName => _saved?.Number ?? "the new purchase order";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override async Task RevertToSavedAsync()
    {
        if (EditingId != 0)
        {
            var (detail, stock) = await FetchAsync(EditingId, CancellationToken.None);
            LoadIntoForm(detail, stock);
        }
        else
        {
            StartNew();
        }
    }

    private PurchaseOrderSaveRequest Request() => new(
        new PurchaseOrderDetail(
            EditingId, null, Status, _orderedOn, Supplier?.Id ?? 0, ExpectedOn, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), null, 0, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => new PurchaseOrderLineDetail(
                l.LineId, l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, l.UnitPrice ?? 0m,
                Discount: l.Discount ?? 0m, IsDiscountPercent: l.IsDiscountPercent, IsTaxable: l.IsTaxable))],
            Location?.Id, string.IsNullOrWhiteSpace(SupplierReference) ? null : SupplierReference.Trim()),
        SavedVersionToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        if (!OrderChanged)
        {
            await SaveStockAsync();
            return;
        }

        // The order first; then what's typed on its tabs, over the order as it's now saved.
        var isNew = EditingId == 0;
        var (receive, back) = (ReceiveChanged ? CaptureReceive() : null, ReturnChanged ? CaptureReturn() : null);
        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        receive = OnSavedLines(receive);
        KeepTyped(receive, back);
        if (receive is not null || back is not null)
        {
            await SaveStockAsync();
            return;
        }

        SuccessMessage = isNew ? $"{Number} is saved: goods can come against it." : $"{Number} is saved.";
    }

    // The lines to receive still under one of the order's lines as it's now saved, of its item: a line taken away, or now of
    // another item, lets go of what was under it, as the server's draft does. None left is none to save.
    private PurchaseOrderReceiveSnapshot? OnSavedLines(PurchaseOrderReceiveSnapshot? typed) =>
        typed is null || _saved is not { } saved
            ? typed
            : typed with { Lines = [.. typed.Lines.Where(l => saved.Lines.Any(s => s.Id == l.OrderLineId && s.ItemId == l.ItemId))] } is { Lines.Count: > 0 } kept ? kept : null;

    // Complete Order and Reopen, for someone with Edit, on an order saved as it shows.
    private (ScreenCommand Complete, ScreenCommand Reopen) CompletionCommands() => (
        new ScreenCommand(CompleteAsync, () => !History.IsDirty && AreDetailsReady && CanEdit && PurchaseOrderRules.IsOpen(Status)),
        new ScreenCommand(
            () => RunWithConfirmationAsync(ReopenQuestion(), () => StepAsync(_editor.ReopenAsync, null, "reopened")),
            () => !History.IsDirty && AreDetailsReady && CanEdit && _user.CanEdit(AccessArea.Receiving) && PurchaseOrderRules.IsCompleted(Status)));

    // Reopen's question, naming what it undoes: the receipts and returns that stand are voided, their stock taken back.
    private string ReopenQuestion()
    {
        var undone = Received.Where(l => !l.IsVoided).Select(l => l.Number)
            .Concat(Returned.Where(l => !l.IsVoided).Select(l => l.Number))
            .Distinct()
            .ToList();
        return undone.Count == 0
            ? $"Reopen {Number}? Goods can come against it again."
            : $"Reopen {Number}? {string.Join(", ", undone)} {(undone.Count == 1 ? "is" : "are")} voided: what came goes out of stock again, what went back "
              + "comes back, and the order is open with nothing received. It's refused if some has been used since.";
    }

    // Complete Order: a question when everything has come, else why the rest won't.
    private Task CompleteAsync()
    {
        var endsShort = _saved?.Lines.Any(l => PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity) > 0m) ?? false;
        return endsShort
            ? AskedAsync("Complete Order", $"Some of {Number} is still to come. Why won't the rest come?", reason => StepAsync(_editor.CompleteAsync, reason, "completed"))
            : RunWithConfirmationAsync($"Complete {Number}? Everything ordered has come.", () => StepAsync(_editor.CompleteAsync, null, "completed"));
    }

    private async Task AskedAsync(string title, string question, Func<string, Task> step)
    {
        if (await AskReason.Handle(new TextPromptRequest(title, "Reason", string.Empty, question)) is { } reason && reason.Trim().Length > 0)
        {
            await RunSafelyAsync(() => step(reason.Trim()));
        }
    }

    private async Task StepAsync(Func<PurchaseOrderStep, CancellationToken, Task> take, string? reason, string done)
    {
        await take(new PurchaseOrderStep(EditingId, SavedVersionToSend, reason), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} is {done}.";
    }

    private async Task ShowSavedAsync(int id)
    {
        await LoadCommand.ExecuteAsync();
        var (detail, stock) = await FetchAsync(id, CancellationToken.None);
        SelectedId = id;
        LoadIntoForm(detail, stock);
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
        Location = Location is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Unit = row.Unit is { } u ? Choices.Units.FirstOrDefault(x => x.Id == u.Id) : null;
        }

        TakeReceiveLoad();
        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
        RaisePropertyChanged(nameof(TaxRate));
        RaiseTotalsChanged();
    }

    internal async Task EndLoadAsync(Load load)
    {
        if (load.SavedSince && SelectedId is { } id)
        {
            var (detail, stock) = await FetchAsync(id, CancellationToken.None);
            LoadIntoForm(detail, stock);
        }

        OpenRecordAskedFor();
    }

    protected override int? FindRecordByName(string text) =>
        _view.Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.Summaries.FirstOrDefault(r => r.Id == id) is not { } order)
        {
            return false;
        }

        Pick(order);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
