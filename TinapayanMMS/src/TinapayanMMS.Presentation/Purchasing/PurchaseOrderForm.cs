using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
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
/// Each line has its discount, and the order its taxing scheme and its Subtotal, Discount, tax and Total (docs/adr/0027,
/// 0042); Copy starts a new order like it.
/// </summary>
public sealed partial class PurchaseOrderForm : RecordScreenState<PurchaseOrderFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private static readonly string[] SavedProperties =
    [
        nameof(Status), nameof(StatusText), nameof(Number), nameof(Reason), nameof(RaisedText), nameof(TabTitle),
        nameof(CanEditOrder), nameof(TaxRate), nameof(VatType), nameof(TaxText), nameof(Totals),
        nameof(ShowsReceived), nameof(ShowsReceiveTab), nameof(ReceiveNotYetText), nameof(CanReceive),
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
        NewLine = () => Watched(new PurchaseOrderLineRow());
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
        SaveCommand = new ScreenCommand(
            () => RunSaveAsync(SaveAsync), () => (History.IsDirty || IsUnnumbered) && AreDetailsReady && (CanEditOrder || CanReceive));
        (CompleteCommand, ReopenCommand) = CompletionCommands();
        CancelOrderCommand = new ScreenCommand(
            () => AskedAsync("Cancel Order", "Why is it cancelled?", reason => StepAsync(_editor.CancelAsync, reason, "cancelled")),
            () => !History.IsDirty && CanCancel);
        CopyCommand = ScreenCommand.Of(() => _view.StartCopyOf(Snapshot()), () => AreDetailsReady && EditingId != 0 && _user.CanEdit(AccessArea.PurchaseOrders));
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && CanEdit && (Number is null || (_user.IsAdministrator && NothingHasCome)));
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is { } line && CanEditOrder && !HasCome(line));
    }

    public PurchasingChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    /// <summary>Save: a new order is numbered and open, goods able to come against it (docs/adr/0041).</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Complete Order: ends a placed order, asking why while some of it is still to come.</summary>
    public ScreenCommand CompleteCommand { get; }

    /// <summary>Reopen: a completed order takes goods again, and a cancelled one is open again.</summary>
    public ScreenCommand ReopenCommand { get; }

    public ScreenCommand CancelOrderCommand { get; }

    /// <summary>Copy: a new order with this one's supplier and lines, dated today.</summary>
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
    /// It can be typed into, its lines, supplier, dates, taxing scheme, prices and the rest: a new order, or a saved one at
    /// any step but cancelled, partly received and completed among them (docs/adr/0043), for someone with Edit.
    /// </summary>
    public bool CanEditOrder => CanEdit && (EditingId == 0 || PurchaseOrderRules.CanEdit(Status));

    /// <summary>
    /// Goods have come in on the line: a received line names it, so it keeps its item and unit and isn't taken away
    /// (docs/adr/0043). Taking what came off the Receive tab and saving frees it again (docs/adr/0045).
    /// </summary>
    public bool HasCome(PurchaseOrderLineRow row) =>
        row is { LineId: not 0 } && (_savedStock?.Received ?? []).Any(r => r.PurchaseOrderLineId == row.LineId);

    /// <summary>It can be cancelled: open, nothing come against it, for someone with Edit.</summary>
    public bool CanCancel => CanEdit && EditingId != 0 && PurchaseOrderRules.CanCancel(Status) && Lines.All(l => l.Received == 0m);

    /// <summary>It can be reopened: completed or cancelled, for someone with Edit.</summary>
    public bool CanReopen => CanEdit && EditingId != 0 && PurchaseOrderRules.CanReopen(Status);

    // An order saved as a draft before orders were numbered on their first save: it reads as open, with no number yet.
    private bool IsUnnumbered => EditingId != 0 && _saved is { Number: null };

    // Whether the order's own part, its header and lines, differs from the one saved: a new order's always does, and one
    // not yet numbered, which Save numbers typed into or not. Receive posts over the order as saved, so it waits.
    private bool OrderChanged => _saved is not { } saved || saved.Number is null || !(CaptureSnapshot() with { Receive = null }).SavesSameAs(ToSnapshot(saved));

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

    /// <summary>
    /// The supplier; another picked puts the order on their taxing scheme, or on No VAT when they have none in use, until
    /// it's completed: then correcting the supplier leaves the order's tax as it is (docs/adr/0043). The prices the form
    /// filled in become theirs (docs/adr/0053).
    /// </summary>
    public Choice? Supplier
    {
        get => _supplier;
        set
        {
            var another = value?.Id != _supplier?.Id;
            if (RaiseAndSetIfChanged(ref _supplier, value) && another && !IsBusyApplying && value is not null)
            {
                if (!IsCompleted)
                {
                    TakeSupplierTax(value.Id, Choices.SchemeOfSupplier(value.Id));
                }

                TakeSupplierPrices();
            }
        }
    }

    // An item being picked sets its line's unit: that's not a switch of units to rescale the price by.
    private bool _pickingItem;

    private DateOnly? _expectedOn;

    public DateOnly? ExpectedOn { get => _expectedOn; set => RaiseAndSetIfChanged(ref _expectedOn, value); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<PurchaseOrderLineRow> Lines { get; } = [];

    public Func<PurchaseOrderLineRow> NewLine { get; }

    private PurchaseOrderLineRow? _selectedLine;

    public PurchaseOrderLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    public IEnumerable<ReceivingItemChoice> ItemsFor(PurchaseOrderLineRow row) => Choices.Items.Where(i => i.IsActive || i.Id == row.Item?.Id);

    /// <summary>Goods can have come against it: placed, or since.</summary>
    public bool ShowsReceived => PurchaseOrderRules.HasBeenPlaced(Status);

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
            Show(ToSnapshot(detail) with { Receive = ReceiveSnapshotOf(detail, stock) }, detail.Lines);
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
            Show(new PurchaseOrderFormSnapshot(0, _view.Today, null, null, string.Empty, []), []);
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaiseSavedChanged();
    }

    /// <summary>Copy: a new draft like <paramref name="copy"/>, dated today with no expected day; unsaved.</summary>
    internal void StartCopyOf(PurchaseOrderFormSnapshot copy)
    {
        StartNew();
        ApplyRestore(() => Show(
            copy with
            {
                EditingId = 0, OrderedOn = _view.Today, ExpectedOn = null, Lines = [.. copy.Lines.Select(l => l with { LineId = 0, IsFilled = false })],
                Receive = null,
            },
            []));
        History.RefreshDirty();
    }

    private static PurchaseOrderFormSnapshot ToSnapshot(PurchaseOrderDetail d) => new(
        d.Id, d.OrderedOn, d.SupplierId, d.ExpectedOn, d.Remarks ?? string.Empty,
        [.. d.Lines.Select(l => new PurchaseOrderLineSnapshot(
            l.Id, l.ItemId, l.UnitId, l.Quantity, l.UnitPrice, l.Discount == 0m ? null : l.Discount, l.IsDiscountPercent))],
        TaxingSchemeId: d.TaxingSchemeId, PricesIncludeTax: d.VatType == VatType.Inclusive);

    private void Show(PurchaseOrderFormSnapshot s, IReadOnlyList<PurchaseOrderLineDetail> saved)
    {
        EditingId = s.EditingId;
        _orderedOn = s.OrderedOn;
        RaisePropertyChanged(nameof(OrderedOnValue));
        Supplier = Choices.Suppliers.FirstOrDefault(c => c.Id == s.SupplierId);
        TaxingScheme = Choices.TaxingSchemes.FirstOrDefault(t => t.Id == s.TaxingSchemeId);
        (_taxedAnew, _schemesRead) = (s.IsTaxedAnew, Choices.TaxingSchemes);
        SetPricesIncludeTax(s.PricesIncludeTax);
        ExpectedOn = s.ExpectedOn;
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            var row = new PurchaseOrderLineRow
            {
                LineId = line.LineId,
                Received = line.LineId == 0 ? 0m : saved.FirstOrDefault(l => l.Id == line.LineId)?.ReceivedStandardQuantity ?? 0m,
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                Discount = line.Discount,
                IsDiscountPercent = line.IsDiscountPercent,
            };
            if (line.IsFilled)
            {
                row.Fill(line.UnitPrice);
            }

            Lines.Add(Watched(row));
        }

        SelectedLine = null;
        ShowReceive(s.Receive);
        RaiseTotalsChanged();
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

                // With no price known, one typed before the item was picked stays; another item's doesn't.
                if (PriceFor(item, row.Unit) is { } known)
                {
                    row.Fill(known);
                }
                else if (row.ItemBefore is not null)
                {
                    row.Fill(null);
                }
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
        var from = row.UnitBefore is { } before ? ReceivedLineRow.FactorOf(item, before.Id) ?? SavedFactorOf(row, item, before.Id) : null;
        var to = ReceivedLineRow.FactorOf(item, unit.Id) ?? SavedFactorOf(row, item, unit.Id);
        // The supplier's price is the new unit's while the line is at it; one typed is the same price, of the other unit.
        var typed = row.UnitPrice is not null && from is not null && to is not null && row.UnitPrice != CatalogPriceFor(item, row.UnitBefore);
        if (!typed && CatalogPriceFor(item, unit) is { } catalog)
        {
            row.Fill(catalog);
        }
        else if (from is { } f && to is { } t && row.UnitPrice is { } price)
        {
            var rescaled = UnitConversionRules.Rescale(price, f, t);
            if (row.IsFilled)
            {
                row.Fill(rescaled);
            }
            else
            {
                row.UnitPrice = rescaled;
            }
        }

        if (from is { } fromFactor && to is { } toFactor && !row.IsDiscountPercent && row.Discount is { } off)
        {
            // Never more off than the price the catalog gave the new unit.
            var newOff = UnitConversionRules.Rescale(off, fromFactor, toFactor);
            row.Discount = row.UnitPrice is { } newPrice && newOff > newPrice ? newPrice : newOff;
        }
    }

    /// <summary>
    /// A new line's price, per one of <paramref name="unit"/>: the supplier's last price for the item, else what was paid as it
    /// was last ordered, from anyone; none without either. A supplier's 0, which only an import says, is none. Any VAT is in
    /// both (docs/adr/0053), and taken out where the order's prices are without it.
    /// </summary>
    internal decimal? PriceFor(ReceivingItemChoice item, UnitOfMeasureDetail? unit) => PriceFor(item, unit, Supplier?.Id, (VatType, TaxRate));

    private decimal? PriceFor(ReceivingItemChoice item, UnitOfMeasureDetail? unit, int? supplierId, (VatType Type, decimal Rate) vat) =>
        CatalogPriceFor(item, unit, supplierId, vat) ?? (unit is not null && ReceivedLineRow.FactorOf(item, unit.Id) is { } factor
            && Choices.LastPrices.FirstOrDefault(p => p.ItemId == item.Id) is { } last
                ? VatRules.Convert(
                    VatRules.Paid(UnitConversionRules.Rescale(last.StandardUnitPrice, 1m, factor), last.VatType, last.TaxRate), VatType.Inclusive, vat.Type, vat.Rate)
                : null);

    private decimal? CatalogPriceFor(ReceivingItemChoice item, UnitOfMeasureDetail? unit) => CatalogPriceFor(item, unit, Supplier?.Id, (VatType, TaxRate));

    private decimal? CatalogPriceFor(ReceivingItemChoice item, UnitOfMeasureDetail? unit, int? supplierId, (VatType Type, decimal Rate) vat) =>
        unit is not null && ReceivedLineRow.FactorOf(item, unit.Id) is { } factor
        && Choices.Prices.FirstOrDefault(p => p.SupplierId == supplierId && p.ItemId == item.Id) is { LastPrice: > 0m and var price } entry
            ? VatRules.Convert(UnitConversionRules.Rescale(price, entry.UnitFactor, factor), VatType.Inclusive, vat.Type, vat.Rate)
            : null;

    public PurchaseOrderFormSnapshot Snapshot() => CaptureSnapshot();

    protected override PurchaseOrderFormSnapshot CaptureSnapshot() =>
        new(EditingId, _orderedOn, Supplier?.Id, ExpectedOn, Remarks, [.. Lines.Select(l => l.ToSnapshot())], CaptureReceive(), TaxingScheme?.Id, _pricesIncludeTax, _taxedAnew);

    protected override void RestoreSnapshot(PurchaseOrderFormSnapshot snapshot, PurchaseOrderFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot, _saved?.Lines ?? []));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && (CanEditOrder || EditingId == 0 || CanReceive);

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

    /// <summary>
    /// A table's rows as Save takes them (the order's lines, the Receive tab's rows): all but the blank ones at
    /// the bottom (Insert Line with no line picked, left as it is). One left blank between rows stays, so Save refuses it as
    /// "Line 2: pick the item." for the table's second row, rather than leave it out and number the rows under it one short.
    /// </summary>
    private static IEnumerable<T> ToSave<T>(ObservableCollection<T> rows, Func<T, bool> isBlank)
    {
        var end = rows.Count;
        while (end > 0 && isBlank(rows[end - 1]))
        {
            end--;
        }

        return rows.Take(end);
    }

    private PurchaseOrderSaveRequest Request() => new(
        new PurchaseOrderDetail(
            EditingId, null, Status, _orderedOn, Supplier?.Id ?? 0, ExpectedOn, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), null, 0, null, null,
            [.. ToSave(Lines, static l => l.IsBlank).Select(l => new PurchaseOrderLineDetail(
                l.LineId, l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, l.UnitPrice ?? 0m,
                Discount: l.Discount ?? 0m, IsDiscountPercent: l.IsDiscountPercent))],
            // The place and the supplier's reference an order had before its form lost them (docs/adr/0027), kept as saved.
            _saved?.LocationId, _saved?.SupplierReference, TaxingSchemeId: TaxingScheme?.Id, VatType: VatType),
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

        EnsurePricesKnown();

        // The order first; then what's typed on its tabs, over the order as it's now saved.
        var isNew = EditingId == 0;
        var receive = ReceiveChanged ? CaptureReceive() : null;
        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        receive = OnSavedLines(receive);
        KeepTyped(receive);
        if (receive is not null)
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

    // Complete Order and Reopen, for someone with the order's own Edit right (reopening leaves what came, docs/adr/0045),
    // on an order saved as it shows.
    private (ScreenCommand Complete, ScreenCommand Reopen) CompletionCommands() => (
        new ScreenCommand(CompleteAsync, () => !History.IsDirty && AreDetailsReady && CanEdit && PurchaseOrderRules.IsOpen(Status)),
        new ScreenCommand(
            () => RunWithConfirmationAsync(ReopenQuestion(), () => StepAsync(_editor.ReopenAsync, null, "reopened")),
            () => !History.IsDirty && AreDetailsReady && CanReopen));

    // Reopen's question: it only reopens (docs/adr/0045), so it says what stays; a cancelled order is simply open again.
    private string ReopenQuestion() =>
        PurchaseOrderRules.Now(Status) == PurchaseOrderStatus.Cancelled ? $"Reopen {Number}? It's open again, as it was before it was cancelled, and goods can come against it."
        : (_savedStock?.Received ?? []).Count == 0 ? $"Reopen {Number}? Goods can come against it again."
        : $"Reopen {Number}? What came in on it stays received and in stock, and the rest is on order again.";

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
        var before = CaptureSnapshot();
        Supplier = Supplier is { } s ? Choices.Suppliers.FirstOrDefault(x => x.Id == s.Id) : null;
        TaxingScheme = TaxingScheme is { } t ? Choices.TaxingSchemes.FirstOrDefault(x => x.Id == t.Id) : null;
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Unit = row.Unit is { } u ? Choices.Units.FirstOrDefault(x => x.Id == u.Id) : null;
        }

        TakeRatesRead(before);
        TakeReceiveLoad();
        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
        RaiseTaxChanged();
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
