using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>
/// The Sales Orders view: the orders in folders by the day they were taken (<see cref="List"/>), beside a strip of tabs,
/// each an order's form (<see cref="SalesOrderForm"/>), new ones among them. An order picked in the list opens in the
/// preview tab; New starts one. As TinapayanRMS's record views. What a form offers (the customers, the products, every
/// customer's own prices and the rates a new order starts with) is read with the list, so picking a customer prices the
/// lines at once.
/// </summary>
public sealed class SalesOrdersState : RecordViewState<SalesOrderForm>, IFolderedListHost<SalesOrderSummary>, IPrintScreen
{
    private readonly ISalesOrderRepository _orders;
    private readonly ICustomerRepository _customers;
    private readonly IProductRepository _products;
    private readonly ISalesSettingsRepository _settings;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Subject<SalesOrderPrintout> _printRequests = new();

    public SalesOrdersState(
        ISalesOrderRepository orders, ICustomerRepository customers, IProductRepository products, ISalesSettingsRepository settings, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _orders = orders;
        _customers = customers;
        _products = products;
        _settings = settings;
        _clock = clock;
        _logger = logger;
        List = new SalesOrdersList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));
        PrintCommand = new ScreenCommand(() => Form?.PrintCommand.ExecuteAsync() ?? Task.CompletedTask, () => Form?.PrintCommand.CanExecute() == true);

        // The view opens on a blank form in its preview tab, as TinapayanRMS's record views do.
        Show(AddTab(isPreview: true));
    }

    public SalesOrdersList List { get; }

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    /// <summary>The Vim keys' <c>:print</c>: the order showing.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>Asked to print an order: the window's links show it in the Print dialog.</summary>
    public IObservable<SalesOrderPrintout> PrintRequests => _printRequests;

    internal void Print(SalesOrderPrintout printout) => _printRequests.OnNext(printout);

    private IReadOnlyList<Customer> _customerList = [];

    /// <summary>Every customer, by name: the active ones are offered for a new order, and any an order is for shows.</summary>
    public IReadOnlyList<Customer> Customers
    {
        get => _customerList;
        private set => RaiseAndSetIfChanged(ref _customerList, value);
    }

    private IReadOnlyList<Product> _productList = [];

    /// <summary>Every product, by name: the active ones are offered for a line.</summary>
    public IReadOnlyList<Product> Products
    {
        get => _productList;
        private set
        {
            if (RaiseAndSetIfChanged(ref _productList, value))
            {
                ActiveProducts = [.. value.Where(p => p.IsActive)];
            }
        }
    }

    /// <summary>
    /// The products a line can be picked for: the active ones, by name. Kept as the products are read, so every line's
    /// picker is given the same list until they're read again.
    /// </summary>
    public IReadOnlyList<Product> ActiveProducts { get; private set; } = [];

    private ILookup<int, CustomerPrice> _prices = Array.Empty<CustomerPrice>().ToLookup(p => p.CustomerId);

    private SalesSettings _salesSettings = new();

    /// <summary>The rates a new order starts with (Settings → Sales and Dates).</summary>
    public SalesSettings SalesSettings
    {
        get => _salesSettings;
        private set => RaiseAndSetIfChanged(ref _salesSettings, value);
    }

    /// <summary>The customer's own prices.</summary>
    internal IEnumerable<CustomerPrice> PricesOf(int customerId) => _prices[customerId];

    internal Customer? CustomerOf(int customerId) => Customers.FirstOrDefault(c => c.Id == customerId);

    /// <summary>
    /// A customer typed into an order that isn't one yet, added (the order's Customer picker): the next C- code among
    /// every customer as they are now, the name and kind asked, and otherwise a new customer's start (regular VAT, no
    /// withholding, cash), which Customers fills in. The customers are read again, for every tab; the one added, as read.
    /// </summary>
    internal async Task<Customer?> AddCustomerAsync(string name, CustomerKind kind)
    {
        var codes = (await _customers.GetAllAsync(CancellationToken.None)).Select(c => c.Code);
        var id = await _customers.SaveAsync(new Customer { Code = CustomerRules.NextCode(codes), Name = name, Kind = kind }, CancellationToken.None);
        Customers = await _customers.GetAllAsync(CancellationToken.None);
        foreach (var tab in Tabs.All)
        {
            tab.Form.CustomersChanged();
        }

        return CustomerOf(id);
    }

    internal Product? ProductOf(int productId) => Products.FirstOrDefault(p => p.Id == productId);

    /// <summary>A copy of an order as a new draft (Copy to New): its customer and lines, taken today, in a tab of its own.</summary>
    internal void StartCopy(SalesOrder draft) => OpenDraft(form => form.StartCopy(draft));

    protected override RecordList ViewList => List;

    protected override SalesOrderForm NewForm() => new(this, _orders, _clock, _logger);

    private async Task LoadAsync()
    {
        var orders = await _orders.GetSummariesAsync(CancellationToken.None);
        var customers = await _customers.GetAllAsync(CancellationToken.None);
        var products = await _products.GetAllAsync(CancellationToken.None);
        var prices = await _customers.GetAllPricesAsync(CancellationToken.None);
        var settings = await _settings.GetAsync(CancellationToken.None);
        DateText.Style = settings.DateStyle;
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Customers = customers;
                Products = [.. products.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
                RaisePropertyChanged(nameof(ActiveProducts));
                _prices = prices.ToLookup(p => p.CustomerId);
                SalesSettings = settings;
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

    private void OpenFromList(SalesOrderSummary order, bool keep = false) => OpenInTab(order.Id, keep, form => form.Pick(order.Id));

    /// <summary>IRecordOpener: the order in the view's address (Back, Forward, Find), shown as a pick in the list shows it.</summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (!List.Reveal(id))
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(List.Rows.First(o => o.Id == id));
    }

    /// <summary>The Vim command line's <c>:e number</c>.</summary>
    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, o => o.Number, text) is not { } order)
        {
            return false;
        }

        OpenRecord(order.Id);
        return true;
    }

    /// <summary>Deletes a draft once it's confirmed; its tab closes.</summary>
    internal Task DeleteAsync(int id, string name, SalesOrderForm? asker) =>
        DeleteRecordAsync(id, asker, $"Delete {name}?", () => _orders.DeleteAsync(id, CancellationToken.None));

    int? IFolderedListHost<SalesOrderSummary>.ShowingRecordId => Form?.EditingId is > 0 and var id ? id : null;

    void IFolderedListHost<SalesOrderSummary>.Pick(SalesOrderSummary record) => OpenFromList(record);

    void IFolderedListHost<SalesOrderSummary>.KeepOpen(SalesOrderSummary record) => OpenFromList(record, keep: true);

    void IFolderedListHost<SalesOrderSummary>.StartNew() => OpenDraft(form => form.StartNew());
}
