using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.App;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.App;

/// <summary>Find (Ctrl+K): every customer, product and sales order by name, best first, opened on its screen. TinapayanRMS's tests, over SMS's records.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class QuickFindStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private readonly TestClock _clock = new(new DateTime(2026, 12, 7, 9, 0, 0));

    [Test]
    public Task Customers_and_products_are_found_by_name_or_code_and_say_what_they_are() => UiThread.RunAsync(async () =>
    {
        var (pandesal, ensaymada, business, _) = await AddShopAsync();
        await AddCustomerAsync("C-0003", "Old Kanto Store", isActive: false);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.Query = "kanto";

        find.Results.Select(r => (r.Screen, r.Kind, r.Group)).Should().Equal(
            (AppScreen.Customers, "Customer", (string?)null),
            (AppScreen.Customers, "Customer", "Inactive"));
        find.Results[0].Id.Should().Be(business.Id);
        find.SelectedResult.Should().Be(find.Results[0], "Enter opens the best match");

        find.Query = "PAS-001";
        find.Results.Select(r => (r.Screen, r.Id, r.Name, r.Group)).Should().Equal((AppScreen.Products, ensaymada.Id, "Ensaymada (PAS-001)", "Pastries"));
        pandesal.Id.Should().NotBe(ensaymada.Id);
    });

    [Test]
    public Task A_sales_order_is_found_by_its_number_or_customer_with_its_status_and_day() => UiThread.RunAsync(async () =>
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = new SalesOrderRepository(CreateDbContextFactory(), _clock);
        SalesOrder Order(SalesOrderStatus status) => new()
        {
            CustomerId = business.Id, Status = status, OrderDate = new DateOnly(2026, 12, 7), NeededOn = new DateOnly(2026, 12, 8), VatPercent = 12m, ScPwdDiscountPercent = 20m,
            Lines = [new SalesOrderLine { SortOrder = 1, ProductId = pandesal.Id, ProductCode = pandesal.Code, ProductName = pandesal.Name, Unit = "pc", IsVatable = true, Quantity = 100m, UnitPrice = 4.5m }],
        };
        var confirmed = await orders.SaveAsync(Order(SalesOrderStatus.Confirmed), Cancellation);
        var draft = await orders.SaveAsync(Order(SalesOrderStatus.Draft), Cancellation);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.Query = "SO-2026-0001";
        var byNumber = find.Results.Select(r => (r.Screen, r.Id, r.Name, r.Kind, r.Group)).ToList();
        find.Query = "draft kainan";
        var byCustomer = find.Results.Select(r => (r.Id, r.Name, r.Group)).ToList();

        byNumber.Should().Equal((AppScreen.SalesOrders, confirmed, "SO-2026-0001 Kainan sa Kanto", "Sales Order", "Confirmed · 12/07/2026"));
        byCustomer.Should().Equal((draft, "Draft Kainan sa Kanto", "Draft · 12/07/2026"));
    });

    [Test]
    public void Every_word_is_matched_ignoring_case_and_accents_with_the_closest_names_first()
    {
        QuickFindResult[] records =
        [
            new(AppScreen.Products, 1, "Cheese Ensaymada", "Product", null),
            new(AppScreen.Products, 2, "Ensaymada", "Product", null),
            new(AppScreen.Products, 3, "Ensaymada Ube", "Product", null),
            new(AppScreen.Products, 4, "Mini-Ensaymada", "Product", null),
            new(AppScreen.Products, 5, "Pansensaymada", "Product", null),
            new(AppScreen.Products, 6, "Crème Fraîche", "Product", null),
        ];

        QuickFindState.Match(records, " ensaymada ").Select(r => r.Id).Should().Equal([2, 3, 1, 4, 5], "exact, starts with, a word starts with, then holds it");
        QuickFindState.Match(records, "ube ENSAY").Select(r => r.Id).Should().Equal(3);
        QuickFindState.Match(records, "creme fraiche").Select(r => r.Id).Should().Equal(6);
        QuickFindState.Match(records, "   ").Should().BeEmpty();
    }

    [Test]
    public Task Nothing_typed_or_nothing_found_says_so() => UiThread.RunAsync(async () =>
    {
        await AddProductAsync("PAN-001", "Pandesal", 5m);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.ResultsNote.Should().Be("Type part of a name.");
        find.Query = "zzz";

        find.Results.Should().BeEmpty();
        find.SelectedResult.Should().BeNull();
        find.ResultsNote.Should().Be("Nothing is named anything like \"zzz\".");
    });

    private QuickFindState Create() =>
        new(new CustomerRepository(CreateDbContextFactory()), new ProductRepository(CreateDbContextFactory()), new SalesOrderRepository(CreateDbContextFactory(), _clock),
            new LoggerConfiguration().CreateLogger());
}
