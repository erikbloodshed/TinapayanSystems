using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Infrastructure.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Infrastructure.Tests.Persistence;

/// <summary>
/// Customers and products as they're kept: a customer's own prices saved with them, a code and a name each once, and one
/// a sales order names kept rather than deleted.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class CustomerPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private CustomerRepository Customers() => new(CreateDbContextFactory());

    private ProductRepository Products() => new(CreateDbContextFactory());

    [Test]
    public async Task A_customer_is_saved_with_their_prices_which_a_later_save_replaces()
    {
        var pandesal = await AddProductAsync("PAN-001", "Pandesal", 5m);
        var ensaymada = await AddProductAsync("PAS-001", "Ensaymada", 35m, "Pastries");
        var customers = Customers();

        var id = await customers.SaveAsync(
            new Customer
            {
                Code = "C-0001", Name = "  Kainan sa Kanto ", Kind = CustomerKind.Business, Tin = "123-456-789-00000", WithholdingTaxPercent = 1m,
                Prices = [new CustomerPrice { ProductId = pandesal.Id, Price = 4.5m }],
            },
            Cancellation);
        var saved = (await customers.GetAsync(id, Cancellation))!;
        saved.Prices = [new CustomerPrice { ProductId = ensaymada.Id, Price = 32m }];
        await customers.SaveAsync(saved, Cancellation);

        var again = (await customers.GetAsync(id, Cancellation))!;
        again.Name.Should().Be("Kainan sa Kanto");
        (await customers.GetPricesAsync(id, Cancellation)).Select(p => (p.ProductId, p.Price)).Should().Equal((ensaymada.Id, 32m));
    }

    [Test]
    public async Task A_code_or_a_name_another_customer_has_is_refused_in_words()
    {
        await AddCustomerAsync("C-0001", "Kainan sa Kanto");
        var customers = Customers();

        var sameCode = () => customers.SaveAsync(new Customer { Code = "c-0001", Name = "Another" }, Cancellation);
        var sameName = () => customers.SaveAsync(new Customer { Code = "C-0002", Name = "KAINAN SA KANTO" }, Cancellation);

        await sameCode.Should().ThrowAsync<BusinessRuleException>().WithMessage("Another customer has the code*");
        await sameName.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's a customer named*");
    }

    [Test]
    public async Task A_customer_or_product_on_a_sales_order_stays_and_one_on_none_is_deleted()
    {
        var (pandesal, ensaymada, business, senior) = await AddShopAsync();
        await new SalesOrderRepository(CreateDbContextFactory(), new TestClock(new DateTime(2026, 12, 7, 9, 0, 0))).SaveAsync(
            new SalesOrder
            {
                CustomerId = business.Id, OrderDate = new DateOnly(2026, 12, 7), NeededOn = new DateOnly(2026, 12, 8), VatPercent = 12m, ScPwdDiscountPercent = 20m,
                Lines = [new SalesOrderLine { ProductId = pandesal.Id, ProductCode = "PAN-001", ProductName = "Pandesal", Unit = "pc", IsVatable = true, Quantity = 1m, UnitPrice = 5m }],
            },
            Cancellation);

        var deleteCustomer = () => Customers().DeleteAsync(business.Id, Cancellation);
        var deleteProduct = () => Products().DeleteAsync(pandesal.Id, Cancellation);
        await Customers().DeleteAsync(senior.Id, Cancellation);
        await Products().DeleteAsync(ensaymada.Id, Cancellation);

        await deleteCustomer.Should().ThrowAsync<BusinessRuleException>().WithMessage("Kainan sa Kanto has an order, so they stay*");
        await deleteProduct.Should().ThrowAsync<BusinessRuleException>().WithMessage("Pandesal is on an order, so it stays*");
        (await Customers().GetAllAsync(Cancellation)).Select(c => c.Name).Should().Equal("Kainan sa Kanto");
        (await Products().GetAllAsync(Cancellation)).Select(p => p.Name).Should().Equal("Pandesal");
    }

    [Test]
    public async Task A_product_save_over_one_made_since_it_was_opened_is_refused()
    {
        var products = Products();
        var id = await products.SaveAsync(new Product { Code = "PAN-001", Name = "Pandesal", Price = 5m }, Cancellation);
        var mine = (await products.GetAsync(id, Cancellation))!;
        var theirs = (await products.GetAsync(id, Cancellation))!;

        theirs.Price = 6m;
        await products.SaveAsync(theirs, Cancellation);
        mine.Price = 5.5m;
        var save = () => products.SaveAsync(mine, Cancellation);

        await save.Should().ThrowAsync<SavedSinceException>();
    }
}
