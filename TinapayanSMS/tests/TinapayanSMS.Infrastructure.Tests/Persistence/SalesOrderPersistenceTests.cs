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
/// Sales orders as they're kept: numbered SO-YYYY-#### with no gaps, the customer's name, TIN and address kept as they were,
/// their figures worked out as they're saved, fixed once confirmed, deleted only as drafts, and a save over another PC's
/// refused. TinapayanBMS reads them by when they last changed.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SalesOrderPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private readonly TestClock _clock = new(new DateTime(2026, 12, 7, 9, 0, 0));

    private SalesOrderRepository CreateRepository() => new(CreateDbContextFactory(), _clock);

    [Test]
    public async Task A_draft_takes_no_number_and_keeps_the_customer_and_its_figures()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();

        var first = await orders.SaveAsync(Draft(business, Line(pandesal, 100m, 4.5m)), Cancellation);

        var saved = (await orders.GetAsync(first, Cancellation))!;
        saved.Number.Should().BeNull();
        saved.CustomerName.Should().Be("Kainan sa Kanto", "taken from the customer, whatever the form sent");
        saved.Status.Should().Be(SalesOrderStatus.Draft);
        saved.Lines.Single().Amount.Should().Be(450m);
        saved.Totals.TotalAmount.Should().Be(450m);
        saved.Totals.WithholdingTaxAmount.Should().Be(4.02m, "1% of 450.00 / 1.12 = 401.79");
        saved.CreatedAt.Should().Be(_clock.Now);
    }

    [Test]
    public async Task Confirming_takes_the_years_next_number_in_the_order_confirmed_and_a_deleted_draft_leaves_no_gap()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var older = await orders.SaveAsync(Draft(business, Line(pandesal, 100m, 4.5m)), Cancellation);
        var deleted = await orders.SaveAsync(Draft(business, Line(pandesal, 5m, 4.5m)), Cancellation);
        var newer = await orders.SaveAsync(Draft(business, Line(pandesal, 10m, 4.5m)), Cancellation);
        await orders.DeleteAsync(deleted, Cancellation);

        var straightOff = await orders.SaveAsync(Confirmed(business, Line(pandesal, 20m, 4.5m)), Cancellation);
        foreach (var id in new[] { newer, older })
        {
            var draft = (await orders.GetAsync(id, Cancellation))!;
            draft.Status = SalesOrderStatus.Confirmed;
            await orders.SaveAsync(draft, Cancellation);
        }

        var numbers = new List<string?>();
        foreach (var id in new[] { straightOff, newer, older })
        {
            numbers.Add((await orders.GetAsync(id, Cancellation))!.Number);
        }

        numbers.Should().Equal("SO-2026-0001", "SO-2026-0002", "SO-2026-0003");
    }

    [Test]
    public async Task A_confirmed_order_is_stamped_and_keeps_its_customers_name_after_the_customer_is_renamed()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var id = await orders.SaveAsync(Draft(business, Line(pandesal, 100m, 4.5m)), Cancellation);
        var draft = (await orders.GetAsync(id, Cancellation))!;

        _clock.Advance(TimeSpan.FromMinutes(5));
        draft.Status = SalesOrderStatus.Confirmed;
        await orders.SaveAsync(draft, Cancellation);
        var customers = new CustomerRepository(CreateDbContextFactory());
        var customer = (await customers.GetAsync(business.Id, Cancellation))!;
        customer.Name = "Kainan sa Kanto Inc.";
        await customers.SaveAsync(customer, Cancellation);

        var confirmed = (await orders.GetAsync(id, Cancellation))!;
        confirmed.Status.Should().Be(SalesOrderStatus.Confirmed);
        confirmed.ConfirmedAt.Should().Be(_clock.Now);
        confirmed.CustomerName.Should().Be("Kainan sa Kanto");
    }

    [Test]
    public async Task A_confirmed_orders_products_cant_change_but_its_notes_can()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var id = await orders.SaveAsync(Confirmed(business, Line(pandesal, 100m, 4.5m)), Cancellation);
        var confirmed = (await orders.GetAsync(id, Cancellation))!;

        confirmed.Notes = "Gate 2";
        await orders.SaveAsync(confirmed, Cancellation);
        var noted = (await orders.GetAsync(id, Cancellation))!;
        noted.Lines[0].Quantity = 200m;
        var change = () => orders.SaveAsync(noted, Cancellation);

        noted.Notes.Should().Be("Gate 2");
        await change.Should().ThrowAsync<BusinessRuleException>().WithMessage("Order SO-2026-0001 is confirmed, so its customer*");
    }

    [Test]
    public async Task An_order_moves_only_forward_and_a_cancelled_one_keeps_its_reason()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var id = await orders.SaveAsync(Confirmed(business, Line(pandesal, 1m, 5m)), Cancellation);
        var confirmed = (await orders.GetAsync(id, Cancellation))!;
        confirmed.Status = SalesOrderStatus.Cancelled;
        confirmed.CancelReason = "The customer called it off";
        await orders.SaveAsync(confirmed, Cancellation);

        var cancelled = (await orders.GetAsync(id, Cancellation))!;
        cancelled.Status = SalesOrderStatus.Confirmed;
        var revive = () => orders.SaveAsync(cancelled, Cancellation);

        (await orders.GetAsync(id, Cancellation))!.CancelReason.Should().Be("The customer called it off");
        await revive.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task Only_a_draft_is_deleted()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var draft = await orders.SaveAsync(Draft(business, Line(pandesal, 1m, 5m)), Cancellation);
        var confirmed = await orders.SaveAsync(Confirmed(business, Line(pandesal, 1m, 5m)), Cancellation);

        await orders.DeleteAsync(draft, Cancellation);
        var delete = () => orders.DeleteAsync(confirmed, Cancellation);

        (await orders.GetAsync(draft, Cancellation)).Should().BeNull();
        await delete.Should().ThrowAsync<BusinessRuleException>().WithMessage("*stays on record*");
    }

    [Test]
    public async Task A_save_over_one_made_since_the_order_was_opened_is_refused()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var id = await orders.SaveAsync(Draft(business, Line(pandesal, 1m, 5m)), Cancellation);
        var mine = (await orders.GetAsync(id, Cancellation))!;
        var theirs = (await orders.GetAsync(id, Cancellation))!;

        theirs.Notes = "Theirs";
        await orders.SaveAsync(theirs, Cancellation);
        mine.Notes = "Mine";
        var save = () => orders.SaveAsync(mine, Cancellation);

        await save.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task TinapayanBMS_reads_the_orders_changed_since_its_last_read_oldest_first_without_drafts_and_the_period_reads_only_sales()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var first = await orders.SaveAsync(Confirmed(business, Line(pandesal, 1m, 5m)), Cancellation);
        var since = (await orders.GetAsync(first, Cancellation))!.ChangedAt;
        _clock.Advance(TimeSpan.FromSeconds(1));
        var second = await orders.SaveAsync(Confirmed(business, Line(pandesal, 2m, 5m)), Cancellation);
        await orders.SaveAsync(Draft(business, Line(pandesal, 3m, 5m)), Cancellation);

        var changed = await orders.GetChangedSinceAsync(since, 100, Cancellation);
        var all = await orders.GetChangedSinceAsync(null, 100, Cancellation);
        var sales = await orders.GetMadeBetweenAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Cancellation);

        changed.Select(o => o.Id).Should().Equal(second);
        all.Select(o => o.Id).Should().Equal(first, second);
        changed.Concat(all).Should().OnlyContain(o => o.Status != SalesOrderStatus.Draft, "a draft isn't TinapayanBMS's to see");
        sales.Select(o => o.Id).Should().Equal([first, second], "a draft isn't a sale");
    }

    [Test]
    public async Task Production_reads_the_confirmed_and_handed_over_orders_needed_in_the_period()
    {
        var (pandesal, _, business, _) = await AddShopAsync();
        var orders = CreateRepository();
        var confirmed = await orders.SaveAsync(Confirmed(business, Line(pandesal, 1m, 5m)), Cancellation);
        var handedOver = (await orders.GetAsync(await orders.SaveAsync(Confirmed(business, Line(pandesal, 2m, 5m)), Cancellation), Cancellation))!;
        handedOver.Status = SalesOrderStatus.Completed;
        await orders.SaveAsync(handedOver, Cancellation);
        var cancelled = (await orders.GetAsync(await orders.SaveAsync(Confirmed(business, Line(pandesal, 3m, 5m)), Cancellation), Cancellation))!;
        (cancelled.Status, cancelled.CancelReason) = (SalesOrderStatus.Cancelled, "Called off");
        await orders.SaveAsync(cancelled, Cancellation);
        await orders.SaveAsync(Draft(business, Line(pandesal, 4m, 5m)), Cancellation);
        var later = Confirmed(business, Line(pandesal, 5m, 5m));
        later.NeededOn = new DateOnly(2026, 12, 10);
        await orders.SaveAsync(later, Cancellation);

        var needed = await orders.GetNeededBetweenAsync(new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9), Cancellation);

        needed.Select(o => o.Id).Should().Equal(confirmed, handedOver.Id);
        needed.Should().OnlyContain(o => o.Lines.Count == 1);
    }

    private static SalesOrder Draft(Customer customer, params SalesOrderLine[] lines) => new()
    {
        CustomerId = customer.Id,
        OrderDate = new DateOnly(2026, 12, 7),
        NeededOn = new DateOnly(2026, 12, 8),
        VatPercent = 12m,
        ScPwdDiscountPercent = 20m,
        WithholdingTaxPercent = customer.WithholdingTaxPercent,
        Lines = [.. lines],
    };

    private static SalesOrder Confirmed(Customer customer, params SalesOrderLine[] lines)
    {
        var order = Draft(customer, lines);
        order.Status = SalesOrderStatus.Confirmed;
        return order;
    }

    private static SalesOrderLine Line(Product product, decimal quantity, decimal price) => new()
    {
        ProductId = product.Id,
        ProductCode = product.Code,
        ProductName = product.Name,
        Unit = product.Unit,
        IsVatable = product.IsVatable,
        Quantity = quantity,
        UnitPrice = price,
    };
}
