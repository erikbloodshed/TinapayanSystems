using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Sms;

/// <summary>
/// Taking TinapayanSMS's sales orders into the Order Register against a real database, SMS stood in for: what comes, what
/// follows SMS, what's left for a person once Production has answered, and where the next import asks from.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SmsOrderImportTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Confirmed = new(2026, 12, 7, 9, 0, 0);

    private readonly FakeSmsOrderSource _sms = new();
    private readonly InMemoryViewStateStore _viewState = new();

    private SmsOrderImport CreateImport(bool on = true, int pageSize = SmsOrderImport.DefaultPageSize)
    {
        if (on)
        {
            new SmsSettings("http://sms-pc:5291", "s3cret").WriteTo(_viewState);
        }

        var factory = CreateDbContextFactory();
        return new SmsOrderImport(_sms, new ProductionOrderRepository(factory), new StoreRepository(factory), _viewState) { PageSize = pageSize };
    }

    private ProductionOrderRepository Orders => new(CreateDbContextFactory());

    private static SmsOrder Order(string number, int minute, string status = "Confirmed", params SmsOrderLine[] lines) => new(
        number, status, new DateOnly(2026, 12, 8), new TimeOnly(6, 30), "Delivery", "Kainan sa Kanto", "PO 17", "Ring the bell",
        Confirmed, status == "Cancelled" ? "The customer called it off" : null, Confirmed.AddMinutes(minute),
        lines.Length > 0 ? lines : [new SmsOrderLine("PAN-001", "Pandesal", 1, 100m)]);

    private async Task<ProductionOrder> TakenAsync(string number)
    {
        var summary = (await Orders.GetSummariesAsync(Cancellation)).Single(o => o.OrderNumber == number);
        return (await Orders.GetAsync(summary.Id, Cancellation))!;
    }

    [Test]
    public async Task With_the_link_off_nothing_is_asked()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0));

        var imported = await CreateImport(on: false).ImportAsync(Cancellation);

        imported.Should().Be(SmsImport.None);
        _sms.AskedSince.Should().BeEmpty();
    }

    [Test]
    public async Task A_confirmed_order_comes_as_a_received_sales_order_from_the_SMS_store()
    {
        _sms.Orders.Add(Order(
            "SO-2026-0001", 0, "Confirmed",
            new SmsOrderLine("PAN-001", "Pandesal", 1, 60m),
            new SmsOrderLine("PAN-001B", "Pandesal (bag)", 1, 40m),
            new SmsOrderLine("DRK-001", "Coffee", null, 2m)));

        var imported = await CreateImport().ImportAsync(Cancellation);

        imported.Added.Should().Be(1);
        var order = await TakenAsync("SO-2026-0001");
        (order.Kind, order.Status, order.CustomerName, order.NeededOn, order.NeededAt, order.Fulfillment, order.ReceivedAt).Should().Be(
            (OrderKind.SalesOrder, OrderStatus.Received, "Kainan sa Kanto", new DateOnly(2026, 12, 8), new TimeOnly(6, 30), Fulfillment.Delivery, Confirmed));
        order.Notes.Should().Be("Customer's ref. PO 17. Ring the bell Not made in-house: Coffee.");
        order.Lines.Select(l => (l.ProductId, l.ProductName, l.Quantity)).Should().Equal((1, "Pandesal", 100m));
        (await Orders.GetSummariesAsync(Cancellation)).Single().StoreName.Should().Be(SmsOrderImport.StoreName);
    }

    [Test]
    public async Task An_order_with_nothing_Production_makes_and_a_completed_one_are_not_taken()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0, "Confirmed", new SmsOrderLine("DRK-001", "Coffee", null, 2m)));
        _sms.Orders.Add(Order("SO-2026-0002", 1, "Completed"));

        var imported = await CreateImport().ImportAsync(Cancellation);

        imported.Should().Be(SmsImport.None with { NeedsAttention = imported.NeedsAttention });
        imported.NeedsAttention.Should().BeEmpty();
        (await Orders.GetSummariesAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task The_next_import_asks_from_a_little_before_the_last_and_takes_an_order_twice_only_once()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0));
        var import = CreateImport();
        await import.ImportAsync(Cancellation);

        var again = await import.ImportAsync(Cancellation);
        await import.ImportAsync(Cancellation);

        again.ChangedAny.Should().BeFalse();
        // SMS answers a quiet ask with the time it was asked from, which doesn't move this PC's place back.
        _sms.AskedSince.Should().Equal(null, Confirmed - SmsOrderImport.Overlap, Confirmed - SmsOrderImport.Overlap);
        SmsSettings.ReadSince(_viewState).Should().Be(Confirmed);
        (await Orders.GetSummariesAsync(Cancellation)).Should().ContainSingle();
    }

    [Test]
    public async Task An_order_saved_in_the_same_instant_as_the_last_of_a_page_comes_on_the_next()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0));
        _sms.Orders.Add(Order("SO-2026-0002", 1));
        _sms.Orders.Add(Order("SO-2026-0003", 1));

        var imported = await CreateImport(pageSize: 2).ImportAsync(Cancellation);

        imported.Added.Should().Be(3);
        _sms.AskedSince.Should().Equal(null, Confirmed.AddMinutes(1).AddTicks(-1));
        SmsSettings.ReadSince(_viewState).Should().Be(Confirmed.AddMinutes(1));
    }

    [Test]
    public async Task A_whole_page_changed_in_one_instant_does_not_ask_for_it_forever()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 1));
        _sms.Orders.Add(Order("SO-2026-0002", 1));
        _sms.Orders.Add(Order("SO-2026-0003", 2));

        await CreateImport(pageSize: 2).ImportAsync(Cancellation);

        _sms.AskedSince.Should().Equal(null, Confirmed.AddMinutes(1).AddTicks(-1), Confirmed.AddMinutes(1));
        (await Orders.GetSummariesAsync(Cancellation)).Should().HaveCount(3);
    }

    [Test]
    public async Task An_order_the_register_refuses_is_told_once_and_asked_for_again_until_it_is_taken()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0) with { CustomerName = "" });
        // Past the next import's overlap, so only asking for it by its number brings it again.
        _sms.Orders.Add(Order("SO-2026-0002", 10));
        var import = CreateImport();

        var first = await import.ImportAsync(Cancellation);
        var second = await import.ImportAsync(Cancellation);
        _sms.Orders[0] = _sms.Orders[0] with { CustomerName = "Kainan sa Kanto" };
        var third = await import.ImportAsync(Cancellation);
        var fourth = await import.ImportAsync(Cancellation);

        first.Added.Should().Be(1);
        first.NeedsAttention.Should().ContainSingle().Which.Should().StartWith("SO-2026-0001 could not be taken into the Order Register: Give the customer's name");
        second.NeedsAttention.Should().BeEmpty();
        SmsSettings.ReadSince(_viewState).Should().Be(Confirmed.AddMinutes(10), "the import moves on past an order it could not take");
        third.Added.Should().Be(1);
        _sms.AskedFor.Should().Equal("SO-2026-0001", "SO-2026-0001");
        fourth.ChangedAny.Should().BeFalse();
        (await TakenAsync("SO-2026-0001")).CustomerName.Should().Be("Kainan sa Kanto");
    }

    [Test]
    public async Task A_refused_order_SMS_then_cancels_is_no_longer_asked_for()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0) with { CustomerName = "" });
        var import = CreateImport();
        await import.ImportAsync(Cancellation);

        _sms.Orders[0] = Order("SO-2026-0001", 10, "Cancelled") with { CustomerName = "" };
        var cancelled = await import.ImportAsync(Cancellation);
        await import.ImportAsync(Cancellation);

        cancelled.Should().Be(SmsImport.None with { NeedsAttention = cancelled.NeedsAttention });
        cancelled.NeedsAttention.Should().BeEmpty();
        _sms.AskedFor.Should().BeEmpty("the cancelling came with the changes, and after it there is nothing to try again");
        (await Orders.GetSummariesAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_change_in_SMS_follows_while_the_order_is_being_checked()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0));
        var import = CreateImport();
        await import.ImportAsync(Cancellation);

        _sms.Orders[0] = Order("SO-2026-0001", 10, "Confirmed", new SmsOrderLine("PAN-001", "Pandesal", 1, 150m));
        var imported = await import.ImportAsync(Cancellation);

        imported.Updated.Should().Be(1);
        (await TakenAsync("SO-2026-0001")).Lines.Single().Quantity.Should().Be(150m);
    }

    [Test]
    public async Task A_cancelled_order_is_marked_not_accepted_with_SMS_reason()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0));
        var import = CreateImport();
        await import.ImportAsync(Cancellation);

        _sms.Orders[0] = Order("SO-2026-0001", 10, "Cancelled");
        var imported = await import.ImportAsync(Cancellation);

        imported.Cancelled.Should().Be(1);
        var order = await TakenAsync("SO-2026-0001");
        (order.Status, order.NotAcceptedReason).Should().Be((OrderStatus.NotAccepted, "Cancelled in TinapayanSMS: The customer called it off"));
    }

    [Test]
    public async Task Once_Production_has_accepted_an_order_a_change_or_cancelling_in_SMS_needs_a_person()
    {
        await AddRecipeProductAsync(1, "Pandesal");
        _sms.Orders.Add(Order("SO-2026-0001", 0));
        _sms.Orders.Add(Order("SO-2026-0002", 1));
        var import = CreateImport();
        await import.ImportAsync(Cancellation);
        foreach (var number in new[] { "SO-2026-0001", "SO-2026-0002" })
        {
            var order = await TakenAsync(number);
            order.Status = OrderStatus.Accepted;
            await Orders.SaveAsync(order, Cancellation);
        }

        _sms.Orders[0] = Order("SO-2026-0001", 10, "Confirmed", new SmsOrderLine("PAN-001", "Pandesal", 1, 150m));
        _sms.Orders[1] = Order("SO-2026-0002", 11, "Cancelled");
        var imported = await import.ImportAsync(Cancellation);
        var again = await import.ImportAsync(Cancellation);

        imported.ChangedAny.Should().BeFalse();
        again.NeedsAttention.Should().BeEmpty("each change is told once, though the next import asks for it again");
        imported.NeedsAttention.Should().SatisfyRespectively(
            first => first.Should().StartWith("SO-2026-0001 changed in TinapayanSMS after Production answered it"),
            second => second.Should().Be("SO-2026-0002 was cancelled in TinapayanSMS after Production accepted it: remove it from the schedule manually."));
        (await TakenAsync("SO-2026-0001")).Lines.Single().Quantity.Should().Be(100m);
        (await TakenAsync("SO-2026-0002")).Status.Should().Be(OrderStatus.Accepted);
    }

    [Test]
    public async Task A_new_address_starts_the_import_over()
    {
        _sms.Orders.Add(Order("SO-2026-0001", 0) with { CustomerName = "" });
        _sms.Orders.Add(Order("SO-2026-0002", 1));
        await CreateImport().ImportAsync(Cancellation);

        new SmsSettings("http://other-pc:5291", null).WriteTo(_viewState);

        SmsSettings.ReadSince(_viewState).Should().BeNull();
        _viewState.ReadList(SmsSettings.RetryKey).Should().BeEmpty();
        _viewState.ReadList(SmsSettings.ToldKey).Should().BeEmpty();
    }
}
