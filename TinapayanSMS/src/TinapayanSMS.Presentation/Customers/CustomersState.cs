using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Customers;

/// <summary>
/// The Customers view: the customers in folders by kind (<see cref="List"/>), beside a strip of tabs, each a customer's
/// form (<see cref="CustomerForm"/>) with their details and their own prices. A customer picked in the list opens in the
/// preview tab; New starts one. As TinapayanRMS's record views.
/// </summary>
public sealed class CustomersState : RecordViewState<CustomerForm>, IFolderedListHost<Customer>
{
    private readonly ICustomerRepository _customers;
    private readonly IProductRepository _products;
    private readonly ILogger _logger;

    public CustomersState(ICustomerRepository customers, IProductRepository products, ILogger logger)
        : base(logger)
    {
        _customers = customers;
        _products = products;
        _logger = logger;
        List = new CustomersList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));

        // The view opens on a blank form in its preview tab, as TinapayanRMS's record views do.
        Show(AddTab(isPreview: true));
    }

    public CustomersList List { get; }

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    private IReadOnlyList<Product> _productList = [];

    /// <summary>Every product, by name: the active ones are offered for a customer's price, and any already priced shows.</summary>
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
    /// The products a price can be given for: the active ones, by name. Kept as the products are read, so every line's
    /// picker is given the same list until they're read again.
    /// </summary>
    public IReadOnlyList<Product> ActiveProducts { get; private set; } = [];

    protected override RecordList ViewList => List;

    protected override CustomerForm NewForm() => new(this, _customers, _logger);

    private async Task LoadAsync()
    {
        var customers = await _customers.GetAllAsync(CancellationToken.None);
        var products = await _products.GetAllAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Products = [.. products.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
                RaisePropertyChanged(nameof(ActiveProducts));
                List.TakeRows(customers);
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

    private void OpenFromList(Customer customer, bool keep = false) => OpenInTab(customer.Id, keep, form => form.Pick(customer.Id));

    /// <summary>IRecordOpener: the customer in the view's address (Back, Forward, Find), shown as a pick in the list shows it.</summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (!List.Reveal(id))
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(List.Rows.First(c => c.Id == id));
    }

    /// <summary>The Vim command line's <c>:e name</c>: the customer the name or code means best.</summary>
    public override bool OpenByName(string text)
    {
        if ((RecordNameMatch.Best(List.Rows, c => c.Name, text) ?? RecordNameMatch.Best(List.Rows, c => c.Code, text)) is not { } customer)
        {
            return false;
        }

        OpenRecord(customer.Id);
        return true;
    }

    /// <summary>Deletes a customer with no orders, once it's confirmed; their tab closes.</summary>
    internal Task DeleteAsync(int id, string name, CustomerForm? asker) =>
        DeleteRecordAsync(id, asker, $"Delete {name}, with their prices? A customer with orders can't be deleted: untick Active instead.", () => _customers.DeleteAsync(id, CancellationToken.None));

    int? IFolderedListHost<Customer>.ShowingRecordId => Form?.EditingId is > 0 and var id ? id : null;

    void IFolderedListHost<Customer>.Pick(Customer record) => OpenFromList(record);

    void IFolderedListHost<Customer>.KeepOpen(Customer record) => OpenFromList(record, keep: true);

    void IFolderedListHost<Customer>.StartNew() => OpenDraft(form => form.StartNew());
}
