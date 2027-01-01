using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Npgsql;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.SalesOrderApi.Contracts;
using TinapayanSMS.SalesOrderApi.Endpoints;
using TinapayanSMS.SalesOrderApi.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.SalesOrderApi.Tests.Endpoints;

/// <summary>
/// The Sales Order API against a real database, through the host Program builds (DatabaseHost with the API on top and a
/// read-only connection), served in memory: the orders TinapayanBMS takes, page by page from when it last asked, never a
/// draft; one by its number; the products; who it answers; and no writes.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SalesOrderApiTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private readonly TestClock _clock = new(new DateTime(2026, 12, 7, 9, 0, 0));

    [Test]
    public async Task Status_says_it_is_TinapayanSMS()
    {
        using var host = await StartAsync();

        (await GetAsync<ApiStatus>(host, "/api/v1/status")).Should().Be(new ApiStatus("TinapayanSMS", 1, SalesOrderEndpoints.AppVersion));
    }

    [Test]
    public async Task The_orders_come_oldest_change_first_without_drafts_with_their_lines_and_rms_products()
    {
        var (pandesal, ensaymada, business, _) = await AddBusinessAsync();
        var first = await SaveAsync(business, SalesOrderStatus.Confirmed, (pandesal, 100m));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await SaveAsync(business, SalesOrderStatus.Draft, (pandesal, 5m));
        _clock.Advance(TimeSpan.FromSeconds(1));
        var second = await SaveAsync(business, SalesOrderStatus.Confirmed, (ensaymada, 12m));
        using var host = await StartAsync();

        var page = await GetAsync<SalesOrderPage>(host, "/api/v1/sales-orders");

        page.Orders.Select(o => (o.Number, o.Status)).Should().Equal(("SO-2026-0001", "Confirmed"), ("SO-2026-0002", "Confirmed")); // the draft between them takes no number
        page.Orders[0].Lines.Should().Equal(new SalesOrderLineInfo(pandesal.Id, "PAN-001", "Pandesal", "pc", 1, 100m));
        page.Orders[0].CustomerName.Should().Be("Kainan sa Kanto");
        page.Orders[0].TotalAmount.Should().Be(450m);
        (page.NextSince, page.HasMore).Should().Be((page.Orders[1].ChangedAt, false));
        (first, second).Should().NotBe((0, 0));
    }

    [Test]
    public async Task A_page_ends_at_its_limit_and_the_next_starts_after_it()
    {
        var (pandesal, _, business, _) = await AddBusinessAsync();
        for (var i = 0; i < 3; i++)
        {
            await SaveAsync(business, SalesOrderStatus.Confirmed, (pandesal, 1m));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        using var host = await StartAsync();

        var first = await GetAsync<SalesOrderPage>(host, "/api/v1/sales-orders?limit=2");
        var next = await GetAsync<SalesOrderPage>(host, $"/api/v1/sales-orders?limit=2&since={first.NextSince:O}");
        var none = await GetAsync<SalesOrderPage>(host, $"/api/v1/sales-orders?since={next.NextSince:O}");

        (first.Orders.Count, first.HasMore).Should().Be((2, true));
        next.Orders.Select(o => o.Number).Should().Equal("SO-2026-0003");
        next.HasMore.Should().BeFalse();
        (none.Orders.Count, none.NextSince).Should().Be((0, next.NextSince));
    }

    [Test]
    public async Task A_cancelled_order_comes_again_with_its_reason_once_it_changes()
    {
        var (pandesal, _, business, _) = await AddBusinessAsync();
        var id = await SaveAsync(business, SalesOrderStatus.Confirmed, (pandesal, 1m));
        using var host = await StartAsync();
        var before = await GetAsync<SalesOrderPage>(host, "/api/v1/sales-orders");

        _clock.Advance(TimeSpan.FromMinutes(1));
        var orders = new SalesOrderRepository(CreateDbContextFactory(), _clock);
        var order = (await orders.GetAsync(id, Cancellation))!;
        order.Status = SalesOrderStatus.Cancelled;
        order.CancelReason = "The customer called it off";
        await orders.SaveAsync(order, Cancellation);
        var after = await GetAsync<SalesOrderPage>(host, $"/api/v1/sales-orders?since={before.NextSince:O}");

        after.Orders.Should().ContainSingle().Which.Should().Match<SalesOrderInfo>(o =>
            o.Status == "Cancelled" && o.CancelReason == "The customer called it off" && o.CancelledAt == _clock.Now);
    }

    [Test]
    public async Task One_order_is_read_by_its_number_and_a_draft_or_none_is_not_found()
    {
        var (pandesal, _, business, _) = await AddBusinessAsync();
        await SaveAsync(business, SalesOrderStatus.Confirmed, (pandesal, 1m));
        await SaveAsync(business, SalesOrderStatus.Draft, (pandesal, 1m));
        using var host = await StartAsync();
        var client = host.GetTestClient();

        (await GetAsync<SalesOrderInfo>(host, "/api/v1/sales-orders/SO-2026-0001")).Number.Should().Be("SO-2026-0001");
        (await client.GetAsync("/api/v1/sales-orders/SO-2026-0002", Cancellation)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/sales-orders/SO-2026-9999", Cancellation)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task The_products_say_which_rms_product_each_is_made_as()
    {
        await AddBusinessAsync();
        using var host = await StartAsync();

        var products = await GetAsync<List<ProductInfo>>(host, "/api/v1/products");

        products.Select(p => (p.Code, p.RmsProductId)).Should().BeEquivalentTo([("PAN-001", (int?)1), ("PAS-001", (int?)null)]);
    }

    [Test]
    public async Task A_limit_out_of_range_is_refused_in_words()
    {
        using var host = await StartAsync();

        var response = await host.GetTestClient().GetAsync("/api/v1/sales-orders?limit=0", Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorOf(response)).Should().Be("Request 1 to 500 orders at a time.");
    }

    [Test]
    public async Task With_a_key_set_a_request_without_it_is_refused_and_with_it_answered()
    {
        using var host = await StartAsync(key: "business-secret");
        var client = host.GetTestClient();

        var without = await client.GetAsync("/api/v1/status", Cancellation);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/status");
        request.Headers.Add(SalesOrderApiHost.ApiKeyHeader, "business-secret");
        var with = await client.SendAsync(request, Cancellation);

        without.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        with.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task Without_a_key_only_this_pc_is_answered()
    {
        using var host = await StartAsync();

        var fromLan = await SendFromAsync(host, "192.168.1.20");
        var fromHere = await SendFromAsync(host, "127.0.0.1");

        fromLan.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        fromHere.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Test]
    public async Task Its_connection_cant_write()
    {
        using var host = await StartAsync();
        var configuration = (IConfiguration)host.Services.GetService(typeof(IConfiguration))!;
        await using var dbContext = new TinapayanSMSDbContext(TinapayanSMSDbContext.CreateOptions(configuration.GetConnectionString("Default")!));

        var write = () => dbContext.Database.ExecuteSqlRawAsync("DELETE FROM products", Cancellation);

        (await write.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ReadOnlySqlTransaction);
    }

    private async Task<int> SaveAsync(Customer customer, SalesOrderStatus status, params (Product Product, decimal Quantity)[] lines) =>
        await new SalesOrderRepository(CreateDbContextFactory(), _clock).SaveAsync(
            new SalesOrder
            {
                CustomerId = customer.Id, Status = status, OrderDate = new DateOnly(2026, 12, 7), NeededOn = new DateOnly(2026, 12, 8),
                VatPercent = 12m, ScPwdDiscountPercent = 20m,
                Lines =
                [
                    .. lines.Select(l => new SalesOrderLine
                    {
                        ProductId = l.Product.Id, ProductCode = l.Product.Code, ProductName = l.Product.Name, Unit = l.Product.Unit,
                        RmsProductId = l.Product.RmsProductId, IsVatable = true, Quantity = l.Quantity, UnitPrice = 4.5m,
                    }),
                ],
            },
            Cancellation);

    private async Task<IHost> StartAsync(string? key = null)
    {
        var host = DatabaseHost.CreateBuilder()
            .AddSalesOrderApi(web => web.UseTestServer())
            .ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            [
                new("ConnectionStrings:Default", fixture.ConnectionString),
                new("SalesOrderApi:Key", key ?? string.Empty),
            ]))
            .ConfigureAppConfiguration(ReadOnlyConnection.Apply)
            .Build();
        await host.StartAsync(Cancellation);
        return host;
    }

    /// <summary>/status as if from <paramref name="address"/>, which only the in-memory server's own context can say.</summary>
    private static Task<HttpContext> SendFromAsync(IHost host, string address) =>
        host.GetTestServer().SendAsync(
            context =>
            {
                context.Request.Method = HttpMethods.Get;
                context.Request.Path = "/api/v1/status";
                context.Connection.RemoteIpAddress = IPAddress.Parse(address);
            },
            Cancellation);

    private static async Task<T> GetAsync<T>(IHost host, string path) =>
        (await host.GetTestClient().GetFromJsonAsync<T>(path, JsonSerializerOptions.Web, Cancellation))!;

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiError>(JsonSerializerOptions.Web, Cancellation))!.Error;
}
