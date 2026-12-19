using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>
/// What came in on a purchase order's Receive tab (docs/adr/0045): Auto Fill, what's still to come, each line's price,
/// and what a line needs before Save settles it with stock.
/// </summary>
public class PurchaseOrderReceivingRulesTests
{
    [Test]
    public async Task Auto_fill_brings_what_is_still_to_come_less_what_is_typed_in_each_lines_own_unit()
    {
        OrderLineToCome[] lines = [new(10, 100m, 25m), new(11, 0m, 1m), new(12, 30m, 1m)];

        var fill = PurchaseOrderReceivingRules.ToFill(lines, [(10, 50m), (12, 30m)]);

        fill.Should().Equal((10, 2m));
        PurchaseOrderReceivingRules.ToFill(lines, []).Should().Equal((10, 4m), (12, 30m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_received_line_names_an_order_line_of_its_item_and_may_bring_more_than_is_to_come()
    {
        var order = Order();

        Refusal(order, Line(orderLineId: null, sacks: 1m)).Should().Be("Line 1: pick the line of PO-2026-0001 it brings in.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m, item: 2)).Should().Be("Line 1: it isn't the item on that line of PO-2026-0001.");
        Refusal(order, Line(orderLineId: 10, sacks: 2m), Line(orderLineId: 10, sacks: 1.5m)).Should().BeNull("more than was ordered comes, the Receive tab having warned");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_received_line_needs_how_much_came_a_place_an_expiry_where_it_expires_and_a_temperature_in_range()
    {
        var order = Order();

        Refusal(order, Line(orderLineId: 10, sacks: 0m)).Should().Be("Line 1: type how much of Bread Flour came, above 0.");
        Refusal(order, Nowhere()).Should().Be("Line 1: pick where Bread Flour is put away.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m, unit: 9)).Should().Be("Line 1: Bread Flour isn't counted in that unit. Pick one of its own.");
        Refusal(order, Chilled(temperature: -80m)).Should().Be("Line 1: a temperature is from -60 to 100 °C.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m), items: Expiring())
            .Should().Be("Line 1: Bread Flour expires. Type its lot's expiry date.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_non_stocked_items_line_comes_in_with_no_lot_expiry_or_shelf_and_needs_no_expiry()
    {
        var line = Line(orderLineId: 10, sacks: 1m);
        (line.LotNumber, line.ExpiryDate, line.Sublocation, line.LotId) = ("L1", new DateOnly(2027, 1, 1), "A1", 5);
        var items = new Dictionary<int, ReceivingItem> { [1] = Expiring()[1] with { IsStocked = false } };

        PurchaseOrderReceivingRules.Normalize(Order(), [line], items);

        (line.LotNumber, line.ExpiryDate, line.Sublocation, line.LotId).Should().Be((string.Empty, (DateOnly?)null, string.Empty, (int?)null));
        (line.StandardQuantity, line.UnitPrice).Should().Be((25m, 1125m), "it still counts against the order, at its price");
        Refusal(Order(), Line(orderLineId: 10, sacks: 1m), items).Should().BeNull("a line that brings no stock in has no lot to date");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_saved_line_brings_stock_in_as_it_did_when_it_was_saved_whatever_its_items_type_is_now()
    {
        var stocked = Items()[1];
        var unstocked = stocked with { IsStocked = false };
        var savedWithLot = new ReceivedLine { Id = 7, ItemId = 1, LotId = 3 };
        var savedWithout = new ReceivedLine { Id = 8, ItemId = 1, LotId = null };

        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { Id = 7, ItemId = 1 }, unstocked, savedWithLot).Should().BeTrue();
        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { Id = 8, ItemId = 1 }, stocked, savedWithout).Should().BeFalse();
        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { ItemId = 1 }, unstocked, null).Should().BeFalse("a new line takes its item's type");
        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { Id = 7, ItemId = 2 }, stocked, savedWithLot).Should().BeTrue("a line given another item takes that item's");
        await Task.CompletedTask;
    }

    [Test]
    public async Task What_is_over_what_is_to_come_is_told_in_each_lines_own_unit_and_rounding_is_not_over()
    {
        OrderLineToCome[] lines = [new(10, 75m, 25m), new(11, 30m, 1m), new(20, 11m, 3m), new(21, 0m, 1m)];

        var over = PurchaseOrderReceivingRules.Over(lines, [(10, 50m), (10, 37.5m), (11, 30m), (20, 11.0001m), (21, 2m)]);

        over.Should().Equal((10, 0.5m), (21, 2m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_received_line_keeps_its_order_lines_price_after_discount_in_its_own_unit_and_takes_its_place()
    {
        var order = Order();
        ReceivedLine[] lines = [Line(orderLineId: 10, sacks: 1m), Line(orderLineId: 10, sacks: 2m, unit: 1)];

        PurchaseOrderReceivingRules.Normalize(order, lines, Items());

        lines.Select(l => l.UnitPrice).Should().Equal(1125m, 45m);
        lines.Select(l => l.SortOrder).Should().Equal(1, 2);
        await Task.CompletedTask;
    }

    [Test]
    public async Task What_is_to_come_typed_in_a_unit_it_does_not_divide_into_is_all_of_it()
    {
        foreach (var (received, packs) in new[] { (1m, 3.6667m), (2m, 3.3333m) })
        {
            // 4 packs of 3 ordered, 1 or 2 come already: 11 or 10 to come, Auto Fill's 3.6667 or 3.3333 packs.
            var order = new PurchaseOrder
            {
                Number = "PO-2026-0002",
                Lines = [new PurchaseOrderLine { Id = 20, ItemId = 1, UnitId = 3, UomFactor = 3m, Quantity = 4m, StandardQuantity = 12m - received }],
            };
            var line = Line(orderLineId: 20, sacks: packs, unit: 3);

            PurchaseOrderReceivingRules.Normalize(order, [line], Items());

            line.StandardQuantity.Should().Be(12m - received);
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_lot_with_no_number_of_the_suppliers_is_named_after_the_order_and_its_row()
    {
        PurchaseOrderReceivingRules.LotNumberFor("PO-2026-0001", 2).Should().Be("PO-2026-0001/2");
        await Task.CompletedTask;
    }

    [Test]
    public async Task How_much_of_an_order_has_come_counts_each_line_up_to_what_it_ordered()
    {
        PurchaseOrderRules.ReceivedPercent([(100m, 75m), (100m, 5m)]).Should().Be(40m);
        PurchaseOrderRules.ReceivedPercent([(100m, 150m), (100m, 0m)]).Should().Be(50m, "what came over a line doesn't count for another");
        PurchaseOrderRules.ReceivedPercent([(3m, 1m)]).Should().Be(33m);
        PurchaseOrderRules.ReceivedPercent([]).Should().Be(0m);
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_nothing_came_in_on_stays_placed_and_one_everything_came_on_stays_open()
    {
        PurchaseOrderLine Ordered(decimal received) => new() { StandardQuantity = 100m, ReceivedStandardQuantity = received };

        PurchaseOrderRules.OpenStatus([Ordered(0m), Ordered(0m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.Placed);
        PurchaseOrderRules.OpenStatus([Ordered(0m), Ordered(25m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.PartlyReceived);
        PurchaseOrderRules.OpenStatus([Ordered(100m), Ordered(100m)])
            .Should().Be(Domain.Enums.PurchaseOrderStatus.PartlyReceived, "only Complete Order completes it");
        await Task.CompletedTask;
    }

    private static string? Refusal(PurchaseOrder order, ReceivedLine line, IReadOnlyDictionary<int, ReceivingItem>? items = null) =>
        Refusal(order, items ?? Items(), line);

    private static string? Refusal(PurchaseOrder order, params ReceivedLine[] lines) => Refusal(order, Items(), lines);

    private static string? Refusal(PurchaseOrder order, IReadOnlyDictionary<int, ReceivingItem> items, params ReceivedLine[] lines)
    {
        try
        {
            PurchaseOrderReceivingRules.Normalize(order, lines, items);
            return null;
        }
        catch (BusinessRuleException refused)
        {
            return refused.Message;
        }
    }

    // 4 sacks of flour at 1,250 less 10%, one come already: 75 kg still to come.
    private static PurchaseOrder Order() => new()
    {
        Number = "PO-2026-0001",
        Lines =
        [
            new PurchaseOrderLine
            {
                Id = 10, SortOrder = 1, ItemId = 1, UnitId = 2, UomFactor = 25m, Quantity = 4m, StandardQuantity = 100m, ReceivedStandardQuantity = 25m,
                UnitPrice = 1250m, Discount = 10m, IsDiscountPercent = true,
            },
        ],
    };

    // Flour in kilos (1), sacks of 25 (2) and packs of 3 (3).
    private static Dictionary<int, ReceivingItem> Items() =>
        new() { [1] = new(1, "Bread Flour", TracksExpiry: false, new Dictionary<int, decimal> { [1] = 1m, [2] = 25m, [3] = 3m }, "kg") };

    private static Dictionary<int, ReceivingItem> Expiring() =>
        new() { [1] = Items()[1] with { TracksExpiry = true } };

    private static ReceivedLine Line(int? orderLineId, decimal sacks, int item = 1, int unit = 2) => new()
    {
        PurchaseOrderLineId = orderLineId ?? 0,
        ItemId = item,
        UnitId = unit,
        Quantity = sacks,
        LocationId = 1,
    };

    private static ReceivedLine Nowhere() => new() { PurchaseOrderLineId = 10, ItemId = 1, UnitId = 2, Quantity = 1m };

    private static ReceivedLine Chilled(decimal temperature)
    {
        var line = Line(orderLineId: 10, sacks: 1m);
        line.Temperature = temperature;
        return line;
    }
}
