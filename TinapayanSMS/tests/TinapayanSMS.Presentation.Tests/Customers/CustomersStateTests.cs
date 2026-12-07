using AwesomeAssertions;
using Serilog;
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
        await AddShopAsync();
        var view = await OpenAsync();

        var opened = (view.Form!.Code, view.Form!.HasUnsavedChanges);
        await view.NewCommand.ExecuteAsync();

        opened.Should().Be(("C-0003", false), "C-0001 and C-0002 are taken, though the form was made before the list was read");
        view.Form!.Code.Should().Be("C-0003");
    });

    [Test]
    public Task A_customers_own_price_starts_at_the_list_price_and_is_saved_with_them() => UiThread.RunAsync(async () =>
    {
        var (_, ensaymada, _, _) = await AddShopAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        form.Name = "Panaderia de Manila";
        form.Kind = CustomerKind.Business;
        form.WithholdingTaxPercent = 1m;

        form.ProductToPrice = view.ActiveProducts.Single(p => p.Id == ensaymada.Id);
        await form.AddPriceCommand.ExecuteAsync();
        var added = form.Prices.Single();
        var listPrice = added.Price;
        added.Price = 32m;
        form.ProductToPrice = view.ActiveProducts.Single(p => p.Id == ensaymada.Id);
        await form.AddPriceCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        listPrice.Should().Be(35m);
        form.Prices.Should().ContainSingle("adding a product priced already picks its line");
        (form.ErrorMessage, form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges).Should().Be(
            ((string?)null, "Panaderia de Manila was saved.", "Panaderia de Manila", false));
        (await new CustomerRepository(CreateDbContextFactory()).GetPricesAsync(form.EditingId, Cancellation))
            .Select(p => (p.ProductId, p.Price)).Should().Equal((ensaymada.Id, 32m));
    });

    [Test]
    public Task A_customer_that_cant_be_saved_says_why_and_keeps_what_was_typed() => UiThread.RunAsync(async () =>
    {
        await AddShopAsync();
        var view = await OpenAsync();
        var form = view.Form!;
        form.Name = "Kainan sa Kanto";

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().StartWith("There's a customer named Kainan sa Kanto");
        (form.EditingId, form.Name, form.HasUnsavedChanges).Should().Be((0, "Kainan sa Kanto", true));
    });

    private async Task<CustomersState> OpenAsync()
    {
        var factory = CreateDbContextFactory();
        var view = new CustomersState(new CustomerRepository(factory), new ProductRepository(factory), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Rows.Count > 0);
        return view;
    }
}
