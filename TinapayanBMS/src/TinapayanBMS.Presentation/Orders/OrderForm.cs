using System.Collections.Immutable;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Orders;

/// <summary>An order's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record OrderFormSnapshot(
    int EditingId,
    OrderKind Kind,
    int? StoreId,
    string OrderNumber,
    string CustomerName,
    DateTime ReceivedAt,
    DateOnly NeededOn,
    TimeOnly? NeededAt,
    Fulfillment Fulfillment,
    string Notes,
    QaDecision QaDecision,
    string QaConditions,
    string QaDecidedBy,
    ImmutableArray<OrderLineSnapshot> Lines) : IFormSnapshot<OrderFormSnapshot>
{
    public bool ShowsSameAs(OrderFormSnapshot other) =>
        this with { Lines = [] } == other with { Lines = [] } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Orders view: an order in the Order Register (SOP-PRD-001, steps 1–4 and 17). While it's being checked
/// its store, dates and products are edited here, with undo, and its checks (OrderCheckRules: controls C1 and C2) show
/// beside them as they're typed, against the day's other accepted orders. Then it's accepted, offered an alternative,
/// or closed as not accepted with its reason; an accepted order is released once its Batch Sheets are back, and a change
/// after acceptance is a new order (Change), which replaces it once accepted. Each of those saves what's typed with it.
/// A Save is refused over a save made since the form opened the order (its xmin).
/// </summary>
public sealed partial class OrderForm : RecordScreenState<OrderFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New order";

    private readonly OrdersState _view;
    private readonly IProductionOrderRepository _orders;
    private readonly TimeProvider _clock;
    private readonly Subject<int?> _picks = new();
    private readonly Subject<ProductionOrder> _checkRequests = new();
    private OrderCheckData _checkData = OrderCheckData.Empty;
    private ProductionOrder? _saved;

    internal OrderForm(OrdersState view, IProductionOrderRepository orders, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _view = view;
        _orders = orders;
        _clock = clock;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(HasUnsavedChanges) or nameof(TabTitle) or nameof(RecordId) or nameof(Checks) or nameof(ShowsQa))
            {
                return;
            }

            History.RefreshDirty();
            RecomputeChecks();
            if (e.PropertyName == nameof(NeededOn))
            {
                RequestCheckData();
            }
        };
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        LoadLatest(_picks, LoadIntoFormAsync);
        LoadLatest(_checkRequests, async (order, cancellation) =>
        {
            var data = await _orders.GetCheckDataAsync(order, cancellation);
            cancellation.ThrowIfCancellationRequested();
            _checkData = data;
            RecomputeChecks();
        });

        SaveCommand = new ScreenCommand(() => RunSaveAsync(() => SaveAsAsync(Status)), () => History.IsDirty);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, OrderNumber, this), () => EditingId != 0 && CanEdit);
        AddLineCommand = new ScreenCommand(() => RunSafelyAsync(AddLine), () => CanEdit && ProductToAdd is not null && QuantityToAdd > 0m);
        RemoveLineCommand = new ScreenCommand(() => RunSafelyAsync(() => AsUndoStep(() => Lines.Remove(SelectedLine!))), () => CanEdit && SelectedLine is not null);
        AcceptCommand = new ScreenCommand(() => RunSaveAsync(AcceptAsync), () => Status == OrderStatus.Received && Lines.Count > 0);
        OfferAlternativeCommand = new ScreenCommand(() => RunSaveAsync(OfferAlternativeAsync), () => Status == OrderStatus.Received);
        CustomerAgreesCommand = new ScreenCommand(
            () => RunSaveAsync(() => SaveAsAsync(OrderStatus.Received, "Back to received. Update the lines, then Accept.")),
            () => Status == OrderStatus.AwaitingAnswer);
        NotAcceptedCommand = new ScreenCommand(() => RunSaveAsync(NotAcceptedAsync), () => EditingId != 0 && CanEdit);
        ReleaseCommand = new ScreenCommand(() => RunSaveAsync(() => SaveAsAsync(OrderStatus.Released, $"Order {OrderNumber} was released.")), () => Status == OrderStatus.Accepted);
        ChangeCommand = ScreenCommand.Of(() => _view.StartChange(ChangeDraft()), () => Status == OrderStatus.Accepted && !History.IsDirty);
        PrintCommand = new ScreenCommand(() => RunSafelyAsync(() => _view.Print(Printout())), () => Status is OrderStatus.Accepted or OrderStatus.NotAccepted && !History.IsDirty);
        ClearForm();
    }

    public OrdersState View => _view;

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

    private OrderStatus _status;

    /// <summary>Where the order is, as saved.</summary>
    public OrderStatus Status
    {
        get => _status;
        private set
        {
            if (RaiseAndSetIfChanged(ref _status, value))
            {
                RaisePropertyChanged(nameof(CanEdit));
                RaisePropertyChanged(nameof(StatusText));
                RaisePropertyChanged(nameof(StatusTone));
                RaisePropertyChanged(nameof(StatusDetail));
            }
        }
    }

    /// <summary>Its store, dates and products can still change: it's not accepted or closed yet.</summary>
    public bool CanEdit => OrderStatusRules.CanEdit(Status);

    /// <summary>Its badge's word: "Received", "Awaiting answer", or "Not saved" while it's new.</summary>
    public string StatusText => _saved is { } saved ? OrderText.StatusOf(saved.Status) : "Not saved";

    /// <summary>Its badge's colour.</summary>
    public FormTone StatusTone => _saved is { } saved ? OrderText.ToneOf(saved.Status) : FormTone.Draft;

    /// <summary>When it got there, and why: "Sat 28 Nov, 10:00 AM", "…: the customer wanted it sooner", "Offered: …".</summary>
    public string? StatusDetail => _saved is not { } saved ? null : saved.Status switch
    {
        OrderStatus.AwaitingAnswer => $"Offered: {saved.AlternativeOffered}",
        OrderStatus.Accepted => Stamp(saved.AcceptedAt),
        OrderStatus.NotAccepted => $"{Stamp(saved.ClosedAt)}: {saved.NotAcceptedReason}",
        OrderStatus.Replaced => $"By a change, {Stamp(saved.ClosedAt)}",
        OrderStatus.Released => Stamp(saved.ClosedAt),
        _ => saved.AlternativeOffered is { } offered ? $"The customer agreed to: {offered}" : "Being checked",
    };

    private IReadOnlyList<OrderCheck> _checks = [];

    /// <summary>The order's checks as it stands, with what's typed (OrderCheckRules).</summary>
    public IReadOnlyList<OrderCheck> Checks
    {
        get => _checks;
        private set => RaiseAndSetIfChanged(ref _checks, value);
    }

    private bool _showsQa;

    /// <summary>A check waits for QA, or QA has decided: QA's decision shows.</summary>
    public bool ShowsQa
    {
        get => _showsQa;
        private set => RaiseAndSetIfChanged(ref _showsQa, value);
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand AddLineCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>Accept: saves it as accepted, once every check passes and QA has decided where it must (C1, C2).</summary>
    public ScreenCommand AcceptCommand { get; }

    /// <summary>Offer Alternative: asks what's offered, and waits for the customer's answer.</summary>
    public ScreenCommand OfferAlternativeCommand { get; }

    /// <summary>Customer Agrees: back to received, for the lines to be changed to the alternative and accepted.</summary>
    public ScreenCommand CustomerAgreesCommand { get; }

    /// <summary>Not Accepted: asks the reason, and closes it.</summary>
    public ScreenCommand NotAcceptedCommand { get; }

    /// <summary>Release: its Batch Sheets are back from the line (step 17).</summary>
    public ScreenCommand ReleaseCommand { get; }

    /// <summary>Change: a new order for a change made after acceptance, in a tab of its own.</summary>
    public ScreenCommand ChangeCommand { get; }

    /// <summary>Print: the written acceptance, or the notice that it isn't accepted.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>Asked for the alternative offered and the reason it isn't accepted; null when cancelled.</summary>
    public Interaction<TextPromptRequest, string?> AskText { get; } = new();

    /// <summary>The user picks the order <paramref name="orderId"/> in the list (or an address): it's read into the form.</summary>
    public void Pick(int? orderId)
    {
        if (orderId != EditingId || orderId is null)
        {
            _picks.OnNext(orderId);
        }
    }

    /// <summary>New: a blank order, received now.</summary>
    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    /// <summary>A change after acceptance (Change on the accepted order): a new order holding what it held, received now.</summary>
    internal void StartChange(ProductionOrder draft)
    {
        ForgetRecordToOpen();
        ClearForm();

        // Measured against a blank order, so it's there to save, and closing its tab asks.
        Fill(draft);
        History.RefreshDirty();
        RequestCheckData();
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
    }

    internal void EndLoad(Load load)
    {
        if (load.SavedSince)
        {
            _picks.OnNext(load.SelectedId);
        }
        else
        {
            RequestCheckData();
        }

        OpenRecordAskedFor();
    }

    private async Task LoadIntoFormAsync(int? orderId, CancellationToken cancellationToken)
    {
        var order = orderId is { } id ? await _orders.GetAsync(id, cancellationToken) : null;
        cancellationToken.ThrowIfCancellationRequested();
        if (order is null)
        {
            ClearForm();
            return;
        }

        LoadIntoForm(order);
    }

    private void LoadIntoForm(ProductionOrder order)
    {
        History.Clear();
        if (order.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = order;
        EditingId = order.Id;
        SavedVersion = order.Version;
        Fill(order);
        Status = order.Status;
        RaisePropertyChanged(nameof(StatusText));
        RaisePropertyChanged(nameof(StatusTone));
        RaisePropertyChanged(nameof(StatusDetail));
        HeaderTitle = order.OrderNumber;
        _view.FormShowsAnother(this, true);
        History.MarkClean();
        RequestCheckData();
    }

    private void Fill(ProductionOrder order)
    {
        Kind = order.Kind;
        StoreId = order.StoreId == 0 ? null : order.StoreId;
        OrderNumber = order.OrderNumber;
        CustomerName = order.CustomerName ?? string.Empty;
        ReceivedAt = order.ReceivedAt;
        NeededOn = order.NeededOn;
        NeededAt = order.NeededAt;
        Fulfillment = order.Fulfillment;
        Notes = order.Notes ?? string.Empty;
        QaDecision = order.QaDecision;
        QaConditions = order.QaConditions ?? string.Empty;
        QaDecidedBy = order.QaDecidedBy ?? string.Empty;
        ChangeOfOrderId = order.ChangeOfOrderId;
        ReplaceLines(order.Lines.Select(l => new OrderLineSnapshot(l.ProductId, l.ProductName, l.Quantity)));
    }

    /// <summary>The accepted order a new one changes; accepting this one replaces it.</summary>
    public int? ChangeOfOrderId { get; private set; }

    private void ClearForm()
    {
        History.Clear();
        FormVersion++;
        _saved = null;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        Status = OrderStatus.Received;
        var now = Now();
        Fill(new ProductionOrder
        {
            Kind = OrderKind.SalesOrder,
            StoreId = _view.DefaultStoreId ?? 0,
            ReceivedAt = now,
            NeededOn = DateOnly.FromDateTime(now).AddDays(1),
        });
        RaisePropertyChanged(nameof(StatusText));
        RaisePropertyChanged(nameof(StatusTone));
        RaisePropertyChanged(nameof(StatusDetail));
        _view.FormShowsAnother(this, false);
        History.MarkClean();
        RequestCheckData();
    }

    private void ReplaceLines(IEnumerable<OrderLineSnapshot> lines)
    {
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(new OrderLineRow(line.ProductId, line.ProductName, line.Quantity, LineChanged));
        }

        SelectedLine = null;
        LineChanged();
    }

    private void LineChanged()
    {
        History.RefreshDirty();
        RecomputeChecks();
        AcceptCommand.Refresh();
    }

    private void AddLine()
    {
        if (ProductToAdd is not { } product || QuantityToAdd <= 0m)
        {
            return;
        }

        var quantity = QuantityToAdd;
        AsUndoStep(() =>
        {
            if (Lines.FirstOrDefault(l => l.ProductId == product.Id) is { } line)
            {
                line.Quantity += quantity;
            }
            else
            {
                Lines.Add(new OrderLineRow(product.Id, product.Name, quantity, LineChanged));
            }
        });
        LineChanged();
        ProductToAdd = null;
        QuantityToAdd = 1m;
    }

    /// <summary>The order as the form holds it, at <paramref name="status"/>.</summary>
    private ProductionOrder Build(OrderStatus status)
    {
        var sortOrder = 0;
        return new ProductionOrder
        {
            Id = EditingId,
            Kind = Kind,
            StoreId = StoreId ?? 0,
            OrderNumber = OrderNumber,
            CustomerName = CustomerName,
            ReceivedAt = ReceivedAt,
            NeededOn = NeededOn,
            NeededAt = NeededAt,
            Fulfillment = Fulfillment,
            Status = status,
            AlternativeOffered = _saved?.AlternativeOffered,
            NotAcceptedReason = _saved?.NotAcceptedReason,
            AcceptedAt = _saved?.AcceptedAt,
            ClosedAt = _saved?.ClosedAt,
            QaDecision = QaDecision,
            QaConditions = QaConditions,
            QaDecidedBy = QaDecidedBy,
            ChangeOfOrderId = ChangeOfOrderId,
            StandingOrderId = _saved?.StandingOrderId,
            Notes = Notes,
            Lines = [.. Lines.Select(l => new ProductionOrderLine { SortOrder = ++sortOrder, ProductId = l.ProductId, ProductName = l.ProductName, Quantity = l.Quantity })],
            Version = SavedVersionToSend ?? 0,
        };
    }

    private async Task SaveAsAsync(OrderStatus status, string? said = null, Action<ProductionOrder>? with = null)
    {
        // A new order is logged as received first, as every order is (step 1), then moved on.
        if (EditingId == 0 && status != OrderStatus.Received)
        {
            await SaveAsync(Build(OrderStatus.Received), string.Empty);
        }

        var order = Build(status);
        with?.Invoke(order);
        await SaveAsync(order, said ?? $"Order {order.OrderNumber.Trim()} was saved.");
    }

    private async Task SaveAsync(ProductionOrder order, string said)
    {
        var id = await _orders.SaveAsync(order, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        if (await _orders.GetAsync(id, CancellationToken.None) is { } saved)
        {
            LoadIntoForm(saved);
        }

        SuccessMessage = said;
    }

    private Task AcceptAsync() =>
        SaveAsAsync(OrderStatus.Accepted, $"Order {OrderNumber.Trim()} accepted. Print the acceptance for the Main Store.", order => order.AcceptedAt = Now());

    private async Task OfferAlternativeAsync()
    {
        var offered = await AskText.Handle(new TextPromptRequest(
            "Offer an Alternative", "Alternative", string.Empty, "e.g. later date, smaller quantity, split delivery, another product"));
        if (!string.IsNullOrWhiteSpace(offered))
        {
            await SaveAsAsync(OrderStatus.AwaitingAnswer, "Alternative offered. Awaiting the customer's answer.", order => order.AlternativeOffered = offered);
        }
    }

    private async Task NotAcceptedAsync()
    {
        var reason = await AskText.Handle(new TextPromptRequest(
            "Not Accepted", "Reason", string.Empty, "The order stays in the register."));
        if (!string.IsNullOrWhiteSpace(reason))
        {
            await SaveAsAsync(OrderStatus.NotAccepted, $"Order {OrderNumber.Trim()} not accepted. Notify the Main Store.", order =>
            {
                order.NotAcceptedReason = reason;
                order.ClosedAt = Now();
            });
        }
    }

    /// <summary>The change's draft: this order's store, dates and products, received now, its number marked as a change.</summary>
    private ProductionOrder ChangeDraft()
    {
        var draft = Build(OrderStatus.Received);
        var store = _view.StoreName(draft.StoreId);
        var changes = _view.List.Rows.Count(o => o.StoreName == store && o.OrderNumber.StartsWith(draft.OrderNumber + "-C", StringComparison.OrdinalIgnoreCase));
        var suffix = $"-C{changes + 1}";
        draft.OrderNumber = (draft.OrderNumber.Length + suffix.Length > ProductionOrder.OrderNumberMaxLength
            ? draft.OrderNumber[..(ProductionOrder.OrderNumberMaxLength - suffix.Length)]
            : draft.OrderNumber) + suffix;
        draft.Id = 0;
        draft.ChangeOfOrderId = EditingId;
        draft.ReceivedAt = Now();
        draft.QaDecision = QaDecision.None;
        draft.QaConditions = null;
        draft.QaDecidedBy = null;
        draft.Notes = null;
        return draft;
    }

    private OrderPrintout Printout()
    {
        var saved = _saved!;
        return new OrderPrintout(
            saved.Status == OrderStatus.Accepted,
            saved.OrderNumber,
            OrderText.KindOf(saved.Kind),
            _view.StoreName(saved.StoreId),
            saved.CustomerName,
            OrderText.NeededText(saved.NeededOn, saved.NeededAt),
            OrderText.FulfillmentOf(saved.Fulfillment),
            OrderText.PrintLines(Lines, _checkData.Rules),
            saved.QaDecision == QaDecision.AcceptWithConditions ? saved.QaConditions : null,
            saved.NotAcceptedReason,
            (saved.Status == OrderStatus.Accepted ? saved.AcceptedAt : saved.ClosedAt) ?? Now(),
            Now());
    }

    private void RequestCheckData()
    {
        if (CanEdit)
        {
            _checkRequests.OnNext(Build(Status));
        }
        else
        {
            RecomputeChecks();
        }
    }

    private void RecomputeChecks()
    {
        if (!CanEdit)
        {
            Checks = [];
            ShowsQa = QaDecision != QaDecision.None;
            return;
        }

        Checks = OrderCheckRules.Check(Build(Status), _checkData);

        // QA's decision shows while a product is over QA's limit, decided or not: decided, its check passes or fails.
        var undecided = Build(Status);
        undecided.QaDecision = QaDecision.None;
        ShowsQa = QaDecision != QaDecision.None || OrderCheckRules.Check(undecided, _checkData).Any(c => c.Outcome == CheckOutcome.NeedsQa);
    }

    private DateTime Now()
    {
        var now = _clock.GetLocalNow().DateTime;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Unspecified);
    }

    private static string Stamp(DateTime? at) => at is { } time ? OrderText.NeededText(DateOnly.FromDateTime(time), TimeOnly.FromDateTime(time)) : string.Empty;

    protected override OrderFormSnapshot CaptureSnapshot() => new(
        EditingId, Kind, StoreId, OrderNumber, CustomerName, ReceivedAt, NeededOn, NeededAt, Fulfillment, Notes, QaDecision, QaConditions, QaDecidedBy,
        [.. Lines.Select(l => new OrderLineSnapshot(l.ProductId, l.ProductName, l.Quantity))]);

    protected override void RestoreSnapshot(OrderFormSnapshot snapshot, OrderFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        Kind = snapshot.Kind;
        StoreId = snapshot.StoreId;
        OrderNumber = snapshot.OrderNumber;
        CustomerName = snapshot.CustomerName;
        ReceivedAt = snapshot.ReceivedAt;
        NeededOn = snapshot.NeededOn;
        NeededAt = snapshot.NeededAt;
        Fulfillment = snapshot.Fulfillment;
        Notes = snapshot.Notes;
        QaDecision = snapshot.QaDecision;
        QaConditions = snapshot.QaConditions;
        QaDecidedBy = snapshot.QaDecidedBy;
        ReplaceLines(snapshot.Lines);
    }

    protected override string UnsavedChangesName => OrderNumber.Trim().Length == 0 ? "the new order" : $"order {OrderNumber.Trim()}";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override async Task RevertToSavedAsync()
    {
        if (_saved is { } saved)
        {
            LoadIntoForm(saved);
        }
        else
        {
            ClearForm();
        }

        await Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, o => o.OrderNumber, text)?.Id;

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

    public void Dispose()
    {
        _picks.Dispose();
        _checkRequests.Dispose();
    }
}
