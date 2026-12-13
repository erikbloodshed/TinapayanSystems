using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Orders;

/// <summary>
/// The Orders view: the Order Register (SOP-PRD-001) in folders by the day each order is needed (<see cref="List"/>),
/// beside a strip of tabs, each an order's form (<see cref="OrderForm"/>), new ones among them. An order picked in the
/// list opens in the preview tab; New starts one. As TinapayanRMS's record views. The products an order can be for are
/// the copy's production-stage products, and the stores those Settings → Orders keeps.
/// </summary>
public sealed class OrdersState : RecordViewState<OrderForm>, IOrdersListHost, IPrintScreen
{
    private readonly IProductionOrderRepository _orders;
    private readonly IStoreRepository _stores;
    private readonly IRecipeCopyRepository _recipes;
    private readonly IStaffRepository _staff;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Subject<OrderPrintout> _printRequests = new();

    public OrdersState(
        IProductionOrderRepository orders, IStoreRepository stores, IRecipeCopyRepository recipes, IStaffRepository staff, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _orders = orders;
        _stores = stores;
        _recipes = recipes;
        _staff = staff;
        _clock = clock;
        _logger = logger;
        List = new OrdersList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));
        PrintCommand = new ScreenCommand(() => Form?.PrintCommand.ExecuteAsync() ?? Task.CompletedTask, () => Form?.PrintCommand.CanExecute() == true);
    }

    public OrdersList List { get; }

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    /// <summary>The Vim keys' <c>:print</c>: the order showing's acceptance, or its notice.</summary>
    public ScreenCommand PrintCommand { get; }

    private IReadOnlyList<Store> _allStores = [];

    /// <summary>The stores an order can be from: the active ones, and any an open order is from.</summary>
    public IReadOnlyList<Store> Stores
    {
        get => _allStores;
        private set => RaiseAndSetIfChanged(ref _allStores, value);
    }

    private IReadOnlyList<RmsProduct> _products = [];

    /// <summary>The current product list: the copy's production-stage products, by name.</summary>
    public IReadOnlyList<RmsProduct> Products
    {
        get => _products;
        private set => RaiseAndSetIfChanged(ref _products, value);
    }

    private IReadOnlyList<string> _qaStaff = [];

    /// <summary>Who can decide for QA: the active QA staff in Settings → Staff.</summary>
    public IReadOnlyList<string> QaStaff
    {
        get => _qaStaff;
        private set => RaiseAndSetIfChanged(ref _qaStaff, value);
    }

    /// <summary>A new order's store: the Main Store, or the first active one.</summary>
    internal int? DefaultStoreId =>
        (Stores.FirstOrDefault(s => s.IsActive && s.Name.Equals("Main Store", StringComparison.OrdinalIgnoreCase))
            ?? Stores.FirstOrDefault(s => s.IsActive))?.Id;

    /// <summary>Asked to print an order's acceptance or notice: the window's links show it in the Print dialog.</summary>
    public IObservable<OrderPrintout> PrintRequests => _printRequests;

    internal Task Print(OrderPrintout printout)
    {
        _printRequests.OnNext(printout);
        return Task.CompletedTask;
    }

    internal string StoreName(int storeId) => Stores.FirstOrDefault(s => s.Id == storeId)?.Name ?? string.Empty;

    /// <summary>Change on an accepted order: a new order holding what it held, in a tab of its own.</summary>
    internal void StartChange(ProductionOrder draft) => OpenDraft(form => form.StartChange(draft));

    protected override RecordList ViewList => List;

    protected override OrderForm NewForm() => new(this, _orders, _clock, _logger);

    private async Task LoadAsync()
    {
        var orders = await _orders.GetSummariesAsync(CancellationToken.None);
        var stores = await _stores.GetAllAsync(CancellationToken.None);
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var staff = await _staff.GetAllAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Stores = stores;
                QaStaff = StaffRules.Holding(staff, StaffRoles.QualityAssurance);
                Products = [.. products.Where(p => p.Stage == RmsStages.Production).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
                List.TakeRows(orders);
            });
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }
        });
        foreach (var (form, load) in loads)
        {
            form.EndLoad(load);
        }

        OpenRecordWaiting();
    }

    private void OpenFromList(OrderSummary order, bool keep = false) => OpenInTab(order.Id, keep, form => form.Pick(order.Id));

    /// <summary>IRecordOpener: the order in the view's address (Back, Forward, Find), shown as a pick in the list shows it.</summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(o => o.Id == id) is not { } order)
        {
            RecordToOpen = id;
            return;
        }

        if (List.VisibleRows.All(o => o.Id != id))
        {
            List.SearchText = string.Empty;
            List.Show = OrderShow.All;
        }

        OpenFromList(order);
    }

    /// <summary>The Vim command line's <c>:e number</c>.</summary>
    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, o => o.OrderNumber, text) is not { } order)
        {
            return false;
        }

        OpenRecord(order.Id);
        return true;
    }

    /// <summary>Deletes an order still being checked once it's confirmed; its tab closes.</summary>
    internal Task DeleteAsync(int id, string orderNumber, OrderForm? asker) =>
        DeleteRecordAsync(id, asker, $"Delete order {orderNumber}? An order closed as not accepted stays in the register; delete only one logged by mistake.", () => _orders.DeleteAsync(id, CancellationToken.None));

    int? IOrdersListHost.SelectedOrderId => Form?.EditingId is > 0 and var id ? id : null;

    void IOrdersListHost.Pick(OrderSummary order) => OpenFromList(order);

    void IOrdersListHost.KeepOpen(OrderSummary order) => OpenFromList(order, keep: true);

    void IOrdersListHost.StartNew() => OpenDraft(form => form.StartNew());

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _printRequests.Dispose();
        }

        base.Dispose(disposing);
    }
}
