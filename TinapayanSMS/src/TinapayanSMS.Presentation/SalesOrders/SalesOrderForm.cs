using System.Collections.Immutable;
using System.Reactive.Subjects;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>A sales order's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record SalesOrderFormSnapshot(
    int EditingId,
    int? CustomerId,
    DateOnly OrderDate,
    DateOnly NeededOn,
    TimeOnly? NeededAt,
    Fulfillment Fulfillment,
    string DeliveryAddress,
    string CustomerReference,
    VatTreatment VatTreatment,
    decimal VatPercent,
    decimal ScPwdDiscountPercent,
    decimal WithholdingTaxPercent,
    decimal OrderDiscountPercent,
    ScPwdKind? ScPwdKind,
    string ScPwdName,
    string ScPwdIdNumber,
    int PaymentTermsDays,
    string Notes,
    ImmutableArray<SalesOrderLineSnapshot> Lines) : IFormSnapshot<SalesOrderFormSnapshot>
{
    public bool ShowsSameAs(SalesOrderFormSnapshot other) =>
        this with { Lines = [] } == other with { Lines = [] } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Sales Orders view: an order's customer, dates and products, its discounts and taxes, and its totals as
/// they're typed (SalesOrderRules). Picking the customer brings their VAT treatment, withholding, terms, address and a
/// Senior Citizen's or PWD's card, and prices every line at their own prices. A draft is edited with undo and saved, then
/// confirmed, which fixes it and offers it to TinapayanBMS; a confirmed order is completed once it's handed over, or
/// cancelled with the reason. A change to a confirmed order is a new one (Copy to New). A Save is refused over a save
/// made since the form opened the order (its xmin).
/// </summary>
public sealed partial class SalesOrderForm : RecordScreenState<SalesOrderFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New sales order";

    private readonly SalesOrdersState _view;
    private readonly ISalesOrderRepository _orders;
    private readonly TimeProvider _clock;
    private readonly Subject<int?> _picks = new();
    private SalesOrder? _saved;

    internal SalesOrderForm(SalesOrdersState view, ISalesOrderRepository orders, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _view = view;
        _orders = orders;
        _clock = clock;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(HasUnsavedChanges) or nameof(TabTitle) or nameof(RecordId) or nameof(Totals) or nameof(Warnings))
            {
                return;
            }

            History.RefreshDirty();
            WorkOut();
        };
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        LoadLatest(_picks, (id, _) => LoadIntoFormAsync(id));

        SaveCommand = new ScreenCommand(() => RunSaveAsync(() => SaveAsAsync(Status)), () => History.IsDirty);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, SalesOrderText.NameOf(_saved?.Number, _saved?.CustomerName), this), () => EditingId != 0 && Status == SalesOrderStatus.Draft);
        AddLineCommand = new ScreenCommand(() => RunSafelyAsync(AddLine), () => CanEdit && ProductToAdd is not null && QuantityToAdd > 0m);
        RemoveLineCommand = new ScreenCommand(() => RunSafelyAsync(() => AsUndoStep(() => Lines.Remove(SelectedLine!))), () => CanEdit && SelectedLine is not null);
        ConfirmCommand = new ScreenCommand(
            () => RunSaveAsync(() => SaveAsAsync(SalesOrderStatus.Confirmed, "confirmed. TinapayanBMS can take it now.")),
            () => Status == SalesOrderStatus.Draft && Lines.Count > 0);
        CompleteCommand = new ScreenCommand(
            () => RunSaveAsync(() => SaveAsAsync(SalesOrderStatus.Completed, "completed.")), () => Status == SalesOrderStatus.Confirmed);
        CancelOrderCommand = new ScreenCommand(() => RunSaveAsync(CancelAsync), () => EditingId != 0 && Status is SalesOrderStatus.Draft or SalesOrderStatus.Confirmed);
        CopyCommand = ScreenCommand.Of(() => _view.StartCopy(Build(SalesOrderStatus.Draft)), () => Lines.Count > 0 && !History.IsDirty);
        ClearForm();
    }

    public SalesOrdersState View => _view;

    private int _editingId;

    /// <summary>The order the form holds: 0 for a new one.</summary>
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

    public int RecordId => EditingId;

    public string TabTitle => HeaderTitle;

    private string _headerTitle = NewTitle;

    /// <summary>The order's number, or "New sales order".</summary>
    public string HeaderTitle
    {
        get => _headerTitle;
        private set
        {
            if (RaiseAndSetIfChanged(ref _headerTitle, value))
            {
                RaisePropertyChanged(nameof(TabTitle));
            }
        }
    }

    private SalesOrderStatus _status;

    /// <summary>Where the order is, as saved.</summary>
    public SalesOrderStatus Status
    {
        get => _status;
        private set
        {
            if (RaiseAndSetIfChanged(ref _status, value))
            {
                RaisePropertyChanged(nameof(CanEdit));
            }
        }
    }

    /// <summary>Its customer, dates, products and figures can still change: it's a draft.</summary>
    public bool CanEdit => SalesOrderStatusRules.CanEdit(Status);

    /// <summary>"Draft: not confirmed yet", "Confirmed Sat 5 Dec 2026, 9:12 AM", "Cancelled …: the customer called it off".</summary>
    public string StatusText => _saved is not { } saved ? "New: not saved yet" : saved.Status switch
    {
        SalesOrderStatus.Confirmed => $"Confirmed {SalesOrderText.Stamp(saved.ConfirmedAt)}",
        SalesOrderStatus.Completed => $"Completed {SalesOrderText.Stamp(saved.CompletedAt)}",
        SalesOrderStatus.Cancelled => $"Cancelled {SalesOrderText.Stamp(saved.CancelledAt)}: {saved.CancelReason}",
        _ => "Draft: not confirmed yet",
    };

    private SalesOrderTotals _totals = new();

    /// <summary>The order's totals as it stands, with what's typed (SalesOrderRules).</summary>
    public SalesOrderTotals Totals
    {
        get => _totals;
        private set => RaiseAndSetIfChanged(ref _totals, value);
    }

    private IReadOnlyList<string> _warnings = [];

    /// <summary>What to look at before confirming: a customer no longer active, a total over their credit limit.</summary>
    public IReadOnlyList<string> Warnings
    {
        get => _warnings;
        private set => RaiseAndSetIfChanged(ref _warnings, value);
    }

    /// <summary>The order has lines for the Senior Citizen or PWD, whose card it then needs.</summary>
    public bool HasScPwdLines => Lines.Any(l => l.IsScPwd);

    /// <summary>The customers offered: the active ones, and the order's own if it's no longer active.</summary>
    public IReadOnlyList<Customer> CustomerChoices => [.. _view.Customers.Where(c => c.IsActive || c.Id == CustomerId)];

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand AddLineCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>Confirm: saves it as confirmed, fixed from then on, and offered to TinapayanBMS.</summary>
    public ScreenCommand ConfirmCommand { get; }

    /// <summary>Complete: it's been handed over.</summary>
    public ScreenCommand CompleteCommand { get; }

    /// <summary>Cancel Order: asks the reason, and cancels it.</summary>
    public ScreenCommand CancelOrderCommand { get; }

    /// <summary>Copy to New: a new draft with this order's customer and lines, taken today.</summary>
    public ScreenCommand CopyCommand { get; }

    /// <summary>Asked for the reason an order is cancelled; null when cancelled.</summary>
    public Interaction<TextPromptRequest, string?> AskText { get; } = new();

    /// <summary>The user picks the order <paramref name="orderId"/> in the list (or an address): it's read into the form.</summary>
    public void Pick(int? orderId)
    {
        if (orderId != EditingId || orderId is null)
        {
            _picks.OnNext(orderId);
        }
    }

    /// <summary>
    /// The user picks <paramref name="customer"/>: their VAT treatment, withholding, terms, address and card come with them,
    /// and every line is priced at their prices. One undo step, as the page calls it within one.
    /// </summary>
    public void PickCustomer(Customer? customer)
    {
        CustomerId = customer?.Id;
        if (customer is null)
        {
            return;
        }

        VatTreatment = customer.VatTreatment;
        WithholdingTaxPercent = customer.WithholdingTaxPercent;
        PaymentTermsDays = customer.PaymentTermsDays;
        DeliveryAddress = customer.Address ?? string.Empty;
        ScPwdKind = customer.ScPwdKind;
        ScPwdName = customer.ScPwdKind is null ? string.Empty : customer.Name;
        ScPwdIdNumber = customer.ScPwdIdNumber ?? string.Empty;
        var prices = _view.PricesOf(customer.Id).ToList();
        foreach (var line in Lines)
        {
            if (_view.ProductOf(line.ProductId) is { } product)
            {
                line.UnitPrice = ProductRules.PriceFor(product, prices);
            }
        }
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    /// <summary>Copy to New's draft: the order as it was, taken today, measured against a blank order so it's there to save.</summary>
    internal void StartCopy(SalesOrder draft)
    {
        ForgetRecordToOpen();
        ClearForm();
        var today = Today();
        draft.OrderDate = today;
        draft.NeededOn = draft.NeededOn < today ? today.AddDays(1) : draft.NeededOn;
        Fill(draft);
        History.RefreshDirty();
    }

    /// <summary>What the form shows as a load sets out.</summary>
    internal sealed class Load
    {
        public int SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = EditingId };

    internal void TakeLoad(Load load)
    {
        if (load.SelectedId != 0 && _view.List.Rows.FirstOrDefault(o => o.Id == load.SelectedId) is { } row)
        {
            load.SavedSince = FollowSavedVersion(row.Version);
        }

        RaisePropertyChanged(nameof(CustomerChoices));
    }

    internal void EndLoad(Load load)
    {
        if (load.SavedSince)
        {
            _picks.OnNext(load.SelectedId);
        }
        else if (EditingId == 0 && !History.IsDirty
            && (VatPercent != _view.SalesSettings.VatPercent || ScPwdDiscountPercent != _view.SalesSettings.ScPwdDiscountPercent))
        {
            // A blank form made before Settings → Sales' rates were read: it starts again with them.
            ClearForm();
        }

        WorkOut();
        OpenRecordAskedFor();
    }

    private async Task LoadIntoFormAsync(int? orderId)
    {
        var order = orderId is { } id ? await _orders.GetAsync(id, CancellationToken.None) : null;
        if (order is null)
        {
            ClearForm();
            return;
        }

        LoadIntoForm(order);
    }

    private void LoadIntoForm(SalesOrder order)
    {
        History.Clear();
        if (order.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = order;
        EditingId = order.Id;
        SavedVersion = order.Version;
        Status = order.Status;
        HeaderTitle = SalesOrderText.TitleOf(order.Number, order.CustomerName);
        Fill(order);
        RaisePropertyChanged(nameof(StatusText));
        _view.FormShowsAnother(this, true);
        History.MarkClean();
    }

    private void ClearForm()
    {
        History.Clear();
        FormVersion++;
        _saved = null;
        EditingId = 0;
        SavedVersion = null;
        Status = SalesOrderStatus.Draft;
        HeaderTitle = NewTitle;
        var today = Today();
        var settings = _view.SalesSettings;
        Fill(new SalesOrder
        {
            OrderDate = today,
            NeededOn = today.AddDays(1),
            VatPercent = settings.VatPercent,
            ScPwdDiscountPercent = settings.ScPwdDiscountPercent,
        });
        RaisePropertyChanged(nameof(StatusText));
        _view.FormShowsAnother(this, false);
        History.MarkClean();
    }

    private void Fill(SalesOrder order)
    {
        CustomerId = order.CustomerId == 0 ? null : order.CustomerId;
        OrderDate = order.OrderDate;
        NeededOn = order.NeededOn;
        NeededAt = order.NeededAt;
        Fulfillment = order.Fulfillment;
        DeliveryAddress = order.DeliveryAddress ?? string.Empty;
        CustomerReference = order.CustomerReference ?? string.Empty;
        VatTreatment = order.VatTreatment;
        VatPercent = order.VatPercent;
        ScPwdDiscountPercent = order.ScPwdDiscountPercent;
        WithholdingTaxPercent = order.WithholdingTaxPercent;
        OrderDiscountPercent = order.OrderDiscountPercent;
        ScPwdKind = order.ScPwdKind;
        ScPwdName = order.ScPwdName ?? string.Empty;
        ScPwdIdNumber = order.ScPwdIdNumber ?? string.Empty;
        PaymentTermsDays = order.PaymentTermsDays;
        Notes = order.Notes ?? string.Empty;
        ReplaceLines(order.Lines.Select(l => new SalesOrderLineSnapshot(
            l.ProductId, l.ProductCode, l.ProductName, l.Unit, l.RmsProductId, l.IsVatable, l.Quantity, l.UnitPrice, l.DiscountPercent, l.IsScPwd)));
        RaisePropertyChanged(nameof(CustomerChoices));
    }

    private void ReplaceLines(IEnumerable<SalesOrderLineSnapshot> lines)
    {
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(new SalesOrderLineRow(line, LineChanged));
        }

        SelectedLine = null;
        LineChanged();
    }

    private void LineChanged()
    {
        History.RefreshDirty();
        WorkOut();
        RaisePropertyChanged(nameof(HasScPwdLines));
        ConfirmCommand.Refresh();
        CopyCommand.Refresh();
    }

    private void AddLine()
    {
        if (ProductToAdd is not { } product || QuantityToAdd <= 0m)
        {
            return;
        }

        var quantity = QuantityToAdd;
        var price = CustomerId is { } customerId ? ProductRules.PriceFor(product, _view.PricesOf(customerId)) : product.Price;
        AsUndoStep(() =>
        {
            if (Lines.FirstOrDefault(l => l.ProductId == product.Id && !l.IsScPwd) is { } line)
            {
                line.Quantity += quantity;
                SelectedLine = line;
            }
            else
            {
                var added = new SalesOrderLineRow(
                    new SalesOrderLineSnapshot(product.Id, product.Code, product.Name, product.Unit, product.RmsProductId, product.IsVatable, quantity, price, 0m, false),
                    LineChanged);
                Lines.Add(added);
                SelectedLine = added;
            }
        });
        LineChanged();
        ProductToAdd = null;
        QuantityToAdd = 1m;
    }

    /// <summary>The order as the form holds it, at <paramref name="status"/>.</summary>
    private SalesOrder Build(SalesOrderStatus status)
    {
        var customer = CustomerId is { } id ? _view.CustomerOf(id) : null;
        var useSaved = _saved is { } saved && saved.CustomerId == CustomerId && !CanEdit;
        return new SalesOrder
        {
            Id = EditingId,
            Number = _saved?.Number,
            OrderDate = OrderDate,
            NeededOn = NeededOn,
            NeededAt = NeededAt,
            Fulfillment = Fulfillment,
            DeliveryAddress = DeliveryAddress,
            CustomerId = CustomerId ?? 0,
            CustomerName = useSaved ? _saved!.CustomerName : customer?.Name ?? string.Empty,
            CustomerTin = useSaved ? _saved!.CustomerTin : customer?.Tin,
            CustomerAddress = useSaved ? _saved!.CustomerAddress : customer?.Address,
            CustomerReference = CustomerReference,
            Status = status,
            VatTreatment = VatTreatment,
            VatPercent = VatPercent,
            ScPwdDiscountPercent = ScPwdDiscountPercent,
            WithholdingTaxPercent = WithholdingTaxPercent,
            OrderDiscountPercent = OrderDiscountPercent,
            ScPwdKind = ScPwdKind,
            ScPwdName = ScPwdName,
            ScPwdIdNumber = ScPwdIdNumber,
            PaymentTermsDays = PaymentTermsDays,
            Notes = Notes,
            CancelReason = _saved?.CancelReason,
            Lines =
            [
                .. Lines.Select((l, i) => new SalesOrderLine
                {
                    SortOrder = i + 1,
                    ProductId = l.ProductId,
                    ProductCode = l.ProductCode,
                    ProductName = l.ProductName,
                    Unit = l.Unit,
                    RmsProductId = l.RmsProductId,
                    IsVatable = l.IsVatable,
                    Quantity = l.Quantity,
                    UnitPrice = l.UnitPrice,
                    DiscountPercent = l.DiscountPercent,
                    IsScPwd = l.IsScPwd,
                }),
            ],
            Version = SavedVersionToSend ?? 0,
        };
    }

    /// <summary>The lines' amounts and the order's totals worked out again, and what to look at before confirming.</summary>
    private void WorkOut()
    {
        var order = Build(Status);
        foreach (var (row, line) in Lines.Zip(order.Lines))
        {
            row.Amount = SalesOrderRules.FiguresOf(line, order).Amount;
        }

        Totals = SalesOrderRules.TotalsOf(order);
        var customer = CustomerId is { } id ? _view.CustomerOf(id) : null;
        List<string> warnings = [];
        if (customer is { IsActive: false } && CanEdit)
        {
            warnings.Add($"{customer.Name} is no longer active.");
        }

        if (customer?.CreditLimit is { } limit && Totals.AmountDue > limit)
        {
            warnings.Add($"The amount due is over {customer.Name}'s credit limit of {SalesOrderText.Money(limit)}.");
        }

        if (Lines.Any(l => l.IsScPwd && l.DiscountPercent != 0m))
        {
            warnings.Add("A Senior Citizen's or PWD's line takes no other discount: the law gives the higher of the two. Take one off.");
        }

        Warnings = warnings;
    }

    private async Task SaveAsAsync(SalesOrderStatus status, string? done = null, Action<SalesOrder>? with = null)
    {
        var order = Build(status);
        with?.Invoke(order);
        var id = await _orders.SaveAsync(order, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        if (await _orders.GetAsync(id, CancellationToken.None) is { } saved)
        {
            LoadIntoForm(saved);
            SuccessMessage = done is not null ? $"Order {saved.Number} was {done}"
                : saved.Number is { } number ? $"Order {number} was saved." : $"The draft for {saved.CustomerName} was saved.";
        }
    }

    private async Task CancelAsync()
    {
        var reason = await AskText.Handle(new TextPromptRequest(
            "Cancel the Order", "Reason", string.Empty, "Why the order is cancelled. It stays on record with its reason; TinapayanBMS learns of it at its next sync."));
        if (!string.IsNullOrWhiteSpace(reason))
        {
            await SaveAsAsync(SalesOrderStatus.Cancelled, "cancelled.", order => order.CancelReason = reason);
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    protected override SalesOrderFormSnapshot CaptureSnapshot() => new(
        EditingId, CustomerId, OrderDate, NeededOn, NeededAt, Fulfillment, DeliveryAddress, CustomerReference, VatTreatment, VatPercent,
        ScPwdDiscountPercent, WithholdingTaxPercent, OrderDiscountPercent, ScPwdKind, ScPwdName, ScPwdIdNumber, PaymentTermsDays, Notes,
        [.. Lines.Select(l => l.Snapshot())]);

    protected override void RestoreSnapshot(SalesOrderFormSnapshot snapshot, SalesOrderFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        CustomerId = snapshot.CustomerId;
        OrderDate = snapshot.OrderDate;
        NeededOn = snapshot.NeededOn;
        NeededAt = snapshot.NeededAt;
        Fulfillment = snapshot.Fulfillment;
        DeliveryAddress = snapshot.DeliveryAddress;
        CustomerReference = snapshot.CustomerReference;
        VatTreatment = snapshot.VatTreatment;
        VatPercent = snapshot.VatPercent;
        ScPwdDiscountPercent = snapshot.ScPwdDiscountPercent;
        WithholdingTaxPercent = snapshot.WithholdingTaxPercent;
        OrderDiscountPercent = snapshot.OrderDiscountPercent;
        ScPwdKind = snapshot.ScPwdKind;
        ScPwdName = snapshot.ScPwdName;
        ScPwdIdNumber = snapshot.ScPwdIdNumber;
        PaymentTermsDays = snapshot.PaymentTermsDays;
        Notes = snapshot.Notes;
        ReplaceLines(snapshot.Lines);
    }

    protected override string UnsavedChangesName => EditingId == 0 ? "the new sales order" : SalesOrderText.NameOf(_saved?.Number, _saved?.CustomerName);

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        if (_saved is { } saved)
        {
            LoadIntoForm(saved);
        }
        else
        {
            ClearForm();
        }

        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, o => o.Number, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != EditingId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.All(o => o.Id != id))
        {
            return false;
        }

        Pick(id);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
