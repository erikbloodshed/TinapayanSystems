using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.Customers;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.Customers;

/// <summary>
/// The Customers view: a new customer's code the next after the highest, their own prices added at the product's list
/// price and saved with them, and a save refused in words.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class CustomersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task The_blank_form_the_view_opens_on_offers_the_code_after_the_highest_once_the_list_is_read() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await OpenAsync();

        var opened = (view.Form!.Code, view.Form!.HasUnsavedChanges);
        await view.NewCommand.ExecuteAsync();

        opened.Should().Be(("C-0003", false), "C-0001 and C-0002 are taken, though the form was made before the list was read");
        view.Form!.Code.Should().Be("C-0003");
    });

    [Test]
    public Task A_customers_own_price_starts_at_the_list_price_and_is_saved_with_them() => UiThread.RunAsync(async () =>
    {
        var (_, ensaymada, _, _) = await AddBusinessAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        form.Name = "Panaderia de Manila";
        form.Kind = CustomerKind.Business;
        form.WithholdingTaxPercent = 1m;

        // The add row, its product picked in its first cell: it joins the prices at the list price, typed over then.
        var added = TypePrice(form, ensaymada.Id);
        var listPrice = (added.ListPrice, added.Price);
        added.Price = 32m;
        await form.SaveCommand.ExecuteAsync();

        listPrice.Should().Be((35m, 35m));
        (form.ErrorMessage, form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges).Should().Be(
            ((string?)null, "Panaderia de Manila was saved.", "Panaderia de Manila", false));
        (await new CustomerRepository(CreateDbContextFactory()).GetPricesAsync(form.EditingId, Cancellation))
            .Select(p => (p.ProductId, p.Price)).Should().Equal((ensaymada.Id, 32m));
    });

    [Test]
    public Task Picking_a_product_they_have_a_price_for_picks_that_line_and_the_add_row_stays_blank() => UiThread.RunAsync(async () =>
    {
        var (pandesal, _, business, _) = await AddBusinessAsync();
        var view = await OpenAsync();
        view.OpenRecord(business.Id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == business.Id);
        var form = view.Form!;

        var again = TypePrice(form, pandesal.Id);

        (again.HasProduct, form.Prices.Count, form.SelectedPrice?.ProductName, form.HasUnsavedChanges).Should().Be((false, 1, "Pandesal", false));
        form.ErrorMessage.Should().StartWith("Pandesal already has a price");
    });

    [Test]
    public Task A_customer_that_cant_be_saved_says_why_and_keeps_what_was_typed() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        form.Name = "Kainan sa Kanto";

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().StartWith("There is a customer named Kainan sa Kanto");
        (form.EditingId, form.Name, form.HasUnsavedChanges).Should().Be((0, "Kainan sa Kanto", true));
    });

    // The new tab's form holds no customer until it's read: the list picked no row for it, in the middle of the click.
    [Test]
    public Task A_row_picked_while_a_kept_tab_shows_opens_in_a_tab_of_its_own_and_stays_picked() => UiThread.RunAsync(async () =>
    {
        var (_, _, business, _) = await AddBusinessAsync();
        var view = await OpenAsync();
        view.OpenRecord(business.Id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == business.Id);
        view.Keep(view.Tabs.Active!);
        var other = view.List.Rows.First(c => c.Id != business.Id).Id;
        var row = view.List.Tree.Find(other)!;

        // As the tree does, which follows the rows picked too: a change to them in the middle of another is refused then.
        view.List.SelectedTreeNodes.CollectionChanged += (_, _) => { };
        view.List.SelectedTreeNode = row;
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == other);

        view.Tabs.All.Select(tab => tab.RecordId).Should().Equal(business.Id, other);
        view.List.SelectedTreeNode.Should().BeSameAs(row);
    });

    // Back, pressed before the customer picked was read: the read went on, and put that one over the one gone back to.
    [Test]
    public Task The_customer_showing_picked_again_while_another_is_read_stays() => UiThread.RunAsync(async () =>
    {
        var (_, _, business, _) = await AddBusinessAsync();
        var customers = new HeldCustomers(new CustomerRepository(CreateDbContextFactory()));
        var view = await OpenAsync(customers);
        view.OpenRecord(business.Id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == business.Id);

        customers.Hold();
        view.List.SelectedTreeNode = view.List.Tree.Find(view.List.Rows.First(c => c.Id != business.Id).Id);
        view.OpenRecord(business.Id);
        view.Form!.Name = "Typed at once";
        customers.Release();
        await view.Form!.WhenIdleAsync();

        (view.Form!.EditingId, view.Form!.Name, view.Form!.HasUnsavedChanges).Should().Be((business.Id, "Typed at once", true));
        view.Tabs.All.Should().ContainSingle().Which.RecordId.Should().Be(business.Id);
        view.List.SelectedTreeNode.Should().BeSameAs(view.List.Tree.Find(business.Id));
    });

    [Test]
    [Arguments(null, "Renamed elsewhere", false)]
    [Arguments("Typed at once", "Typed at once", true)]
    public Task A_customer_saved_on_another_PC_is_read_again_though_another_was_picked_meanwhile_unless_its_typed_in(
        string? typed, string name, bool hasChanges) => UiThread.RunAsync(async () =>
    {
        var (_, _, business, _) = await AddBusinessAsync();
        var customers = new HeldCustomers(new CustomerRepository(CreateDbContextFactory()));
        var view = await OpenAsync(customers);
        view.OpenRecord(business.Id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.EditingId == business.Id);
        var elsewhere = await OpenAsync();
        elsewhere.OpenRecord(business.Id);
        await Settle.UntilAsync(elsewhere.Form!, () => elsewhere.Form!.EditingId == business.Id);
        elsewhere.Form!.Name = "Renamed elsewhere";
        await elsewhere.Form!.SaveCommand.ExecuteAsync();

        customers.Hold();
        await view.LoadCommand.ExecuteAsync();
        view.OpenRecord(view.List.Rows.First(c => c.Id != business.Id).Id);
        view.OpenRecord(business.Id);
        view.Form!.Name = typed ?? view.Form!.Name;
        customers.Release();
        await view.Form!.WhenIdleAsync();

        (view.Form!.EditingId, view.Form!.Name, view.Form!.HasUnsavedChanges).Should().Be((business.Id, name, hasChanges));
    });

    [Test]
    public Task New_while_a_customer_is_read_stays_new() => UiThread.RunAsync(async () =>
    {
        var (_, _, business, _) = await AddBusinessAsync();
        var customers = new HeldCustomers(new CustomerRepository(CreateDbContextFactory()));
        var view = await OpenAsync(customers);

        customers.Hold();
        view.OpenRecord(business.Id);
        await view.NewCommand.ExecuteAsync();
        view.Form!.Name = "Typed at once";
        customers.Release();
        await view.Form!.WhenIdleAsync();

        (view.Form!.EditingId, view.Form!.Name).Should().Be((0, "Typed at once"));
    });

    /// <summary>
    /// The prices table's add row given product <paramref name="productId"/> in its first cell, as LineGrid has it: the add
    /// row is a blank price (NewPrice), which joins the prices the moment it changes.
    /// </summary>
    private static CustomerPriceRow TypePrice(CustomerForm form, int productId)
    {
        var price = form.NewPrice();
        var joined = false;
        price.PropertyChanged += (_, _) =>
        {
            if (!joined)
            {
                joined = true;
                form.Prices.Add(price);
            }
        };
        price.Pick(form.ProductChoices.Single(p => p.Id == productId));
        return price;
    }

    /// <summary>
    /// The customers, a customer's read held up from <see cref="Hold"/> to <see cref="Release"/>: a database near by can answer at
    /// once, and there's nothing to do meanwhile then.
    /// </summary>
    private sealed class HeldCustomers(ICustomerRepository customers) : ICustomerRepository
    {
        private TaskCompletionSource _reading = Done();

        public void Hold() => _reading = new TaskCompletionSource();

        public void Release() => _reading.SetResult();

        public async Task<Customer?> GetAsync(int id, CancellationToken cancellationToken)
        {
            await _reading.Task.WaitAsync(cancellationToken);
            return await customers.GetAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken cancellationToken) => customers.GetAllAsync(cancellationToken);

        public Task<IReadOnlyList<CustomerPrice>> GetPricesAsync(int customerId, CancellationToken cancellationToken) => customers.GetPricesAsync(customerId, cancellationToken);

        public Task<IReadOnlyList<CustomerPrice>> GetAllPricesAsync(CancellationToken cancellationToken) => customers.GetAllPricesAsync(cancellationToken);

        public Task<int> SaveAsync(Customer customer, CancellationToken cancellationToken) => customers.SaveAsync(customer, cancellationToken);

        public Task DeleteAsync(int id, CancellationToken cancellationToken) => customers.DeleteAsync(id, cancellationToken);

        private static TaskCompletionSource Done()
        {
            var done = new TaskCompletionSource();
            done.SetResult();
            return done;
        }
    }

    private async Task<CustomersState> OpenAsync(ICustomerRepository? customers = null)
    {
        var factory = CreateDbContextFactory();
        var view = new CustomersState(customers ?? new CustomerRepository(factory), new ProductRepository(factory), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Rows.Count > 0);
        return view;
    }
}
