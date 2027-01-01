using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>A purchase order as it's kept (docs/adr/0024, 0027, 0041, 0043): its lines' discounts, an item on two lines, its steps and edits.</summary>
public class PurchaseOrderRulesTests
{
    private static readonly Dictionary<int, ReceivingItem> Items = new()
    {
        [1] = new ReceivingItem(1, "Flour", new Dictionary<int, decimal> { [1] = 1m, [2] = 25m }, "kg"),
    };

    [Test]
    public async Task An_item_may_be_on_two_lines_a_free_one_among_them()
    {
        var order = Order(Line(price: 1250m), Line(price: 1250m, discount: 100m, percent: true));

        PurchaseOrderRules.Normalize(order, Items);

        order.Lines.Select(l => l.SortOrder).Should().Equal(1, 2);
        PurchaseOrderTotals.Of(order).Total.Should().Be(2500m, "two sacks purchased, two given free");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_price_is_from_0_to_its_most_and_a_discount_from_0_to_100_percent_or_to_the_price()
    {
        Refusal(Line(price: 100m, discount: -1m)).Should().Be("Line 1: a discount cannot be below 0.");
        Refusal(Line(price: 100m, discount: 100.01m, percent: true)).Should().Be("Line 1: a discount cannot be above 100%.");
        Refusal(Line(price: 100m, discount: 100.01m)).Should().Be("Line 1: a discount off each unit cannot be above its price.");
        Refusal(Line(price: 100m, discount: 100m)).Should().BeNull("a line given free is an amount off as big as its price");
        Refusal(Line(price: -1m)).Should().Be("Line 1: a price cannot be below 0.");
        Refusal(Line(price: PurchaseOrderRules.MaxPrice + 1m)).Should().Be("Line 1: a price cannot be above 9,999,999,999.");

        var rounded = Order(Line(price: 100m, discount: 12.34567m, percent: true));
        PurchaseOrderRules.Normalize(rounded, Items);
        rounded.Lines[0].Discount.Should().Be(12.3457m, "kept to 4 decimals, half away from zero");
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_from_before_orders_were_open_once_saved_reads_as_open()
    {
        Enum.GetValues<PurchaseOrderStatus>().Select(PurchaseOrderRules.Now).Distinct().Should().BeEquivalentTo([
            PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived, PurchaseOrderStatus.Received, PurchaseOrderStatus.ClosedShort,
            PurchaseOrderStatus.Cancelled]);
        PurchaseOrderRules.Now(PurchaseOrderStatus.Submitted).Should().Be(PurchaseOrderStatus.Placed);
        PurchaseOrderRules.Now(PurchaseOrderStatus.Declined).Should().Be(PurchaseOrderStatus.Cancelled, "a declined order was never sent");
        (ReportRules.Words(PurchaseOrderStatus.Approved), ReportRules.StillToCome(PurchaseOrderStatus.Draft, 10m, 4m), ReportRules.StillToCome(PurchaseOrderStatus.Declined, 10m, 4m))
            .Should().Be(("Open", 6m, 0m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_is_edited_at_every_step_but_cancelled()
    {
        Enum.GetValues<PurchaseOrderStatus>().Select(PurchaseOrderRules.Now).Distinct().Where(PurchaseOrderRules.CanEdit).Should().Equal(
            PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived, PurchaseOrderStatus.Received, PurchaseOrderStatus.ClosedShort);
        PurchaseOrderRules.CanEdit(PurchaseOrderStatus.Declined).Should().BeFalse("a declined order reads as cancelled");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_line_goods_came_against_keeps_its_item_and_unit_and_orders_no_less_than_came()
    {
        var stored = Order(Came(7, quantity: 4m, received: 75m), Came(8, quantity: 2m, received: 0m));
        stored.Number = "PO-2026-0001";
        var came = new HashSet<int> { 7 };
        void Check(params PurchaseOrderLine[] typed)
        {
            var order = Order(typed);
            PurchaseOrderRules.Normalize(order, Items);
            PurchaseOrderRules.EnsureWhatCameKept(stored, order, came, Items);
        }

        Check(Came(7, quantity: 3m), Line(900m));
        var gone = () => Check(Came(8, quantity: 2m));
        var otherUnit = () => Check(Came(7, quantity: 75m, unitId: 1));
        var less = () => Check(Came(7, quantity: 2.5m));

        gone.Should().Throw<BusinessRuleException>().WithMessage("Goods have been received against Flour on PO-2026-0001, so its line stays.");
        otherUnit.Should().Throw<BusinessRuleException>().WithMessage("Line 1: goods have been received against it, so it stays Flour in its unit.");
        less.Should().Throw<BusinessRuleException>().WithMessage("Line 1: 3 of Flour was received, so it cannot order less than that.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_line_more_came_against_than_it_ordered_saves_as_it_is_in_the_units_factor_it_came_in()
    {
        var stored = Order(Came(7, quantity: 4m, received: 125m));
        stored.Number = "PO-2026-0001";
        var kept = new Dictionary<int, (int ItemId, int UnitId, decimal Factor)> { [7] = (1, 2, 25m) };
        // The sack has gone from the item's units since the goods came.
        var now = new Dictionary<int, ReceivingItem> { [1] = new ReceivingItem(1, "Flour", new Dictionary<int, decimal> { [1] = 1m }, "kg") };
        PurchaseOrder Check(decimal quantity)
        {
            var order = Order(Came(7, quantity));
            PurchaseOrderRules.Normalize(order, now, kept);
            PurchaseOrderRules.EnsureWhatCameKept(stored, order, new HashSet<int> { 7 }, now);
            return order;
        }

        Check(4m).Lines.Single().StandardQuantity.Should().Be(100m, "the sack it came in is still 25 kg to it");
        Check(4.5m);
        var lowered = () => Check(3m);

        lowered.Should().Throw<BusinessRuleException>().WithMessage("Line 1: 5 of Flour was received, so it cannot order less than that.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_completed_order_is_open_again_when_an_edit_leaves_more_to_come_and_an_open_one_is_never_completed_by_one()
    {
        PurchaseOrderLine Full() => Came(7, quantity: 2m, received: 50m);
        PurchaseOrderLine Short(decimal quantity = 2m) => Came(8, quantity, received: 25m);
        IReadOnlyList<PurchaseOrderLine> before = [Full(), Short()];

        PurchaseOrderRules.AfterEdit(PurchaseOrderStatus.Received, [Full()], [Full(), Came(0, quantity: 2m)])
            .Should().Be(PurchaseOrderStatus.PartlyReceived, "a line added is more to come");
        PurchaseOrderRules.AfterEdit(PurchaseOrderStatus.ClosedShort, before, [Full(), Short(3m)])
            .Should().Be(PurchaseOrderStatus.PartlyReceived, "a quantity raised is more to come than when it was completed short");
        PurchaseOrderRules.AfterEdit(PurchaseOrderStatus.ClosedShort, before, [Full(), Short()])
            .Should().Be(PurchaseOrderStatus.ClosedShort);
        PurchaseOrderRules.AfterEdit(PurchaseOrderStatus.ClosedShort, before, [Full(), Short(1m)])
            .Should().Be(PurchaseOrderStatus.Received, "nothing is short any more");
        PurchaseOrderRules.AfterEdit(PurchaseOrderStatus.PartlyReceived, before, [Full(), Short(1m)])
            .Should().Be(PurchaseOrderStatus.PartlyReceived, "only Complete Order completes an open order");
        await Task.CompletedTask;
    }

    // A saved line of sacks of 25 kg, its standard quantity worked out, with what came of it in kg.
    [Test]
    public async Task A_saved_line_given_another_item_takes_that_items_factor_not_the_one_it_was_saved_at()
    {
        var kept = new Dictionary<int, (int ItemId, int UnitId, decimal Factor)> { [7] = (1, 2, 25m) };
        var items = new Dictionary<int, ReceivingItem>(Items)
        {
            [2] = new ReceivingItem(2, "Sugar", new Dictionary<int, decimal> { [1] = 1m, [2] = 50m }, "kg"),
            [3] = new ReceivingItem(3, "Salt", new Dictionary<int, decimal> { [1] = 1m }, "kg"),
        };
        PurchaseOrderLine Saved(int itemId)
        {
            var order = Order(Came(7, quantity: 2m));
            order.Lines[0].ItemId = itemId;
            PurchaseOrderRules.Normalize(order, items, kept);
            return order.Lines.Single();
        }

        Saved(1).StandardQuantity.Should().Be(50m, "flour keeps the sack it was saved in");
        Saved(2).StandardQuantity.Should().Be(100m, "a sack of sugar is 50 kg, whatever a sack of flour was");
        var salt = () => Saved(3);
        salt.Should().Throw<BusinessRuleException>().WithMessage("Line 1: Salt is not counted in that unit. Select one of its own.");
        await Task.CompletedTask;
    }

    private static PurchaseOrderLine Came(int id, decimal quantity, decimal received = 0m, int unitId = 2) => new()
    {
        Id = id, ItemId = 1, UnitId = unitId, Quantity = quantity, UnitPrice = 1250m, UomFactor = unitId == 2 ? 25m : 1m,
        StandardQuantity = quantity * (unitId == 2 ? 25m : 1m), ReceivedStandardQuantity = received,
    };

    [Test]
    public async Task An_order_is_cancelled_while_open_until_goods_come()
    {
        Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanCancel).Should().Equal(PurchaseOrderStatus.Placed);
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_is_reopened_once_completed_or_cancelled_a_declined_one_from_before_among_them()
    {
        Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanReopen).Should().Equal(
            PurchaseOrderStatus.Declined, PurchaseOrderStatus.Received, PurchaseOrderStatus.ClosedShort, PurchaseOrderStatus.Cancelled);
        await Task.CompletedTask;
    }

    private static string? Refusal(PurchaseOrderLine line)
    {
        try
        {
            PurchaseOrderRules.Normalize(Order(line), Items);
            return null;
        }
        catch (BusinessRuleException refused)
        {
            return refused.Message;
        }
    }

    private static PurchaseOrder Order(params PurchaseOrderLine[] lines) => new() { SupplierId = 1, OrderedOn = new DateOnly(2026, 12, 10), Lines = [.. lines] };

    private static PurchaseOrderLine Line(decimal price, decimal discount = 0m, bool percent = false) =>
        new() { ItemId = 1, UnitId = 2, Quantity = 2m, UnitPrice = price, Discount = discount, IsDiscountPercent = percent };
}
