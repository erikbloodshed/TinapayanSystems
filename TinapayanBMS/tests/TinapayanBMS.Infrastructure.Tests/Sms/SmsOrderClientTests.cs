using System.Net;
using System.Text;
using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Infrastructure.Sms;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Sms;

/// <summary>
/// The client against answers written as TinapayanSMS's Sales Order API writes them (its SalesOrderApiTests check that
/// side), and against an address where nothing listens. No database.
/// </summary>
public class SmsOrderClientTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    [Test]
    public async Task It_asks_for_the_orders_since_a_time_with_the_key_and_reads_the_page()
    {
        HttpRequestMessage? asked = null;
        var client = Client(new SmsSettings("http://sms-pc:5291/", "s3cret"), request =>
        {
            asked = request;
            return Json(HttpStatusCode.OK, """
                {"orders":[{"id":4,"number":"SO-2026-0004","status":"Confirmed","orderDate":"2026-12-07","neededOn":"2026-12-08","neededAt":"06:30:00",
                            "fulfillment":"Delivery","deliveryAddress":"Kanto St.","customerId":1,"customerName":"Kainan sa Kanto","customerReference":"PO 17",
                            "notes":null,"totalAmount":450.00,"confirmedAt":"2026-12-07T09:00:00","completedAt":null,"cancelledAt":null,"cancelReason":null,
                            "changedAt":"2026-12-07T09:00:00.123456",
                            "lines":[{"productId":1,"productCode":"PAN-001","productName":"Pandesal","unit":"pc","rmsProductId":1,"quantity":100.0000}]}],
                 "nextSince":"2026-12-07T09:00:00.123456","hasMore":false}
                """);
        });

        var page = await client.GetChangedSinceAsync(new DateTime(2026, 12, 7, 8, 0, 0), 200, Cancellation);

        asked!.RequestUri.Should().Be(new Uri("http://sms-pc:5291/api/v1/sales-orders?limit=200&since=2026-12-07T08%3A00%3A00.0000000"));
        asked.Headers.GetValues(SmsOrderClient.ApiKeyHeader).Should().Equal("s3cret");
        var order = page.Orders.Should().ContainSingle().Subject;
        (order.Number, order.NeededAt, order.Fulfillment, order.CustomerReference).Should().Be(("SO-2026-0004", new TimeOnly(6, 30), "Delivery", "PO 17"));
        order.Lines.Should().Equal(new SmsOrderLine("PAN-001", "Pandesal", 1, 100m));
        page.NextSince.Should().Be(new DateTime(2026, 12, 7, 9, 0, 0).AddTicks(1234560));
    }

    [Test]
    public async Task A_refusal_comes_in_SMS_own_words()
    {
        var client = Client(new SmsSettings("http://sms-pc:5291", null), _ => Json(HttpStatusCode.BadRequest, """{"error":"Request 1 to 500 orders at a time."}"""));

        var refused = () => client.GetChangedSinceAsync(null, 0, Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("Request 1 to 500 orders at a time.");
    }

    [Test]
    public async Task A_key_refused_says_to_check_it()
    {
        var client = Client(new SmsSettings("http://sms-pc:5291", "wrong"), _ => Json(HttpStatusCode.Unauthorized, """{"error":"Send the key."}"""));

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<SmsUnavailableException>().WithMessage("TinapayanSMS did not accept this computer*");
    }

    [Test]
    public async Task Something_else_at_the_address_is_said_to_be_not_SMS()
    {
        var client = Client(new SmsSettings("http://sms-pc:5291", null), _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>") });

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<SmsUnavailableException>().WithMessage("What answered at http://sms-pc:5291 is not TinapayanSMS's Sales Order API.*");
    }

    [Test]
    public async Task Another_app_API_at_the_address_is_said_to_be_not_SMS()
    {
        // TinapayanRMS's Recipe API, on the next port, answers /status too.
        var client = Client(new SmsSettings("http://sms-pc:5290", null), _ => Json(HttpStatusCode.OK, """{"app":"TinapayanRMS","apiVersion":3}"""));

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<SmsUnavailableException>()
            .WithMessage("What answered at http://sms-pc:5290 is TinapayanRMS, not TinapayanSMS's Sales Order API.*port 5291.");
    }

    [Test]
    public async Task One_order_is_asked_for_by_its_number_and_none_is_null()
    {
        var asked = new List<Uri>();
        var client = Client(new SmsSettings("http://sms-pc:5291", null), request =>
        {
            asked.Add(request.RequestUri!);
            return request.RequestUri!.AbsolutePath.EndsWith("SO-2026-0004", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, """
                    {"id":4,"number":"SO-2026-0004","status":"Cancelled","orderDate":"2026-12-07","neededOn":"2026-12-08","neededAt":null,
                     "fulfillment":"Pickup","deliveryAddress":null,"customerId":1,"customerName":"Kainan sa Kanto","customerReference":null,
                     "notes":null,"totalAmount":450.00,"confirmedAt":"2026-12-07T09:00:00","completedAt":null,"cancelledAt":"2026-12-07T10:00:00",
                     "cancelReason":"Called off","changedAt":"2026-12-07T10:00:00","lines":[]}
                    """)
                : Json(HttpStatusCode.NotFound, """{"error":"There is no sales order SO-2026-0099 confirmed in TinapayanSMS."}""");
        });

        var order = await client.GetOrderAsync("SO-2026-0004", Cancellation);
        var none = await client.GetOrderAsync("SO-2026-0099", Cancellation);

        asked[0].Should().Be(new Uri("http://sms-pc:5291/api/v1/sales-orders/SO-2026-0004"));
        (order!.Status, order.CancelReason).Should().Be(("Cancelled", "Called off"));
        none.Should().BeNull();
    }

    [Test]
    public async Task An_address_where_nothing_listens_says_to_check_SMS_is_running()
    {
        using var http = new HttpClient();
        var client = new SmsOrderClient(http, ViewStateWith(new SmsSettings("http://127.0.0.1:1", null)));

        var refused = () => client.GetStatusAsync(Cancellation);

        await refused.Should().ThrowAsync<SmsUnavailableException>().WithMessage("Could not reach TinapayanSMS at http://127.0.0.1:1.*");
    }

    private static SmsOrderClient Client(SmsSettings settings, Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new AnsweringHandler(answer)), ViewStateWith(settings));

    private static InMemoryViewStateStore ViewStateWith(SmsSettings settings)
    {
        var viewState = new InMemoryViewStateStore();
        settings.WriteTo(viewState);
        return viewState;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class AnsweringHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
