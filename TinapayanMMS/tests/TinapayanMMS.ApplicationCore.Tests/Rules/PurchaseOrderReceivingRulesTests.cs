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
    private static readonly DateOnly Today = new(2026, 12, 9);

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

        Refusal(order, Line(orderLineId: null, sacks: 1m)).Should().Be("Line 1: select the line of PO-2026-0001 it brings in.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m, item: 2)).Should().Be("Line 1: it is not the item on that line of PO-2026-0001.");
        Refusal(order, Line(orderLineId: 10, sacks: 2m), Line(orderLineId: 10, sacks: 1.5m)).Should().BeNull("more than was ordered comes, the Receive tab having warned");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_received_line_needs_how_much_came_in_one_of_its_units_and_a_place()
    {
        var order = Order();

        Refusal(order, Line(orderLineId: 10, sacks: 0m)).Should().Be("Line 1: type how much of Bread Flour came, above 0.");
        Refusal(order, Nowhere()).Should().Be("Line 1: select where Bread Flour is put away.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m, unit: 9)).Should().Be("Line 1: Bread Flour is not counted in that unit. Select one of its own.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_line_comes_today_at_the_latest_and_one_left_as_it_was_saved_passes()
    {
        var (order, early) = (Order(), Today.AddDays(1));
        order.Lines.Add(new PurchaseOrderLine { Id = 11, SortOrder = 2, ItemId = 1, UnitId = 2, UomFactor = 25m, Quantity = 1m, StandardQuantity = 25m, UnitPrice = 1300m });
        var saved = new Dictionary<int, ReceivedLine> { [7] = Came(7, early) };

        Refusal(order, Came(0, Today), Came(0, Today.AddDays(-40))).Should().BeNull();
        Refusal(order, Came(0, Today), Came(0, early)).Should().Be("Line 2: Bread Flour cannot have been received on Dec 10, 2026: today is Dec 9, 2026.");
        Refusal(order, Items(), saved, Came(7, early), Came(0, Today)).Should().BeNull("it was saved so, and holds nothing beside it");
        Refusal(order, Items(), saved, Came(7, early.AddDays(1))).Should().Be("Line 1: Bread Flour cannot have been received on Dec 11, 2026: today is Dec 9, 2026.");
        Refusal(order, Items(), saved, Came(0, early)).Should().Be("Line 1: Bread Flour cannot have been received on Dec 10, 2026: today is Dec 9, 2026.", "a row beside it is its own");
        var ofAnother = Came(7, early);
        ofAnother.PurchaseOrderLineId = 11;
        Refusal(order, Items(), saved, ofAnother).Should().Be("Line 1: Bread Flour cannot have been received on Dec 10, 2026: today is Dec 9, 2026.", "it is another delivery now, at another price");
        await Task.CompletedTask;

        static ReceivedLine Came(int id, DateOnly on)
        {
            var line = Line(orderLineId: 10, sacks: 1m);
            (line.Id, line.ReceivedOn) = (id, on);
            return line;
        }
    }

    [Test]
    public async Task A_non_stocked_items_line_comes_in_bringing_no_stock_and_on_no_shelf()
    {
        var line = Line(orderLineId: 10, sacks: 1m);
        line.Sublocation = "A1";
        var items = new Dictionary<int, ReceivingItem> { [1] = Items()[1] with { IsStocked = false } };

        PurchaseOrderReceivingRules.Normalize(Order(), [line], items, Today);

        (line.BringsStock, line.Sublocation).Should().Be((false, string.Empty));
        (line.StandardQuantity, line.UnitPrice).Should().Be((25m, 1125m), "it still counts against the order, at its price");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_saved_line_brings_stock_in_as_it_did_when_it_was_saved_whatever_its_items_type_is_now()
    {
        var stocked = Items()[1];
        var unstocked = stocked with { IsStocked = false };
        var savedStocked = new ReceivedLine { Id = 7, ItemId = 1, BringsStock = true };
        var savedNot = new ReceivedLine { Id = 8, ItemId = 1, BringsStock = false };

        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { Id = 7, ItemId = 1 }, unstocked, savedStocked).Should().BeTrue();
        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { Id = 8, ItemId = 1 }, stocked, savedNot).Should().BeFalse();
        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { ItemId = 1 }, unstocked, null).Should().BeFalse("a new line takes its item's type");
        PurchaseOrderReceivingRules.BringsStock(new ReceivedLine { Id = 7, ItemId = 2 }, unstocked, savedStocked).Should().BeFalse("a line given another item takes that item's");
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

        PurchaseOrderReceivingRules.Normalize(order, lines, Items(), Today);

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

            PurchaseOrderReceivingRules.Normalize(order, [line], Items(), Today);

            line.StandardQuantity.Should().Be(12m - received);
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task How_much_of_an_order_has_come_counts_each_line_up_to_what_it_ordered()
    {
        PurchaseOrderRules.ReceivedPercent([(100m, 75m), (100m, 5m)]).Should().Be(40m);
        PurchaseOrderRules.ReceivedPercent([(100m, 150m), (100m, 0m)]).Should().Be(50m, "what came over a line does not count for another");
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

    private static string? Refusal(PurchaseOrder order, IReadOnlyDictionary<int, ReceivingItem> items, params ReceivedLine[] lines) =>
        Refusal(order, items, null, lines);

    private static string? Refusal(
        PurchaseOrder order, IReadOnlyDictionary<int, ReceivingItem> items, IReadOnlyDictionary<int, ReceivedLine>? saved, params ReceivedLine[] lines)
    {
        try
        {
            PurchaseOrderReceivingRules.Normalize(order, lines, items, Today, saved);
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
        new() { [1] = new(1, "Bread Flour", new Dictionary<int, decimal> { [1] = 1m, [2] = 25m, [3] = 3m }, "kg") };

    private static ReceivedLine Line(int? orderLineId, decimal sacks, int item = 1, int unit = 2) => new()
    {
        PurchaseOrderLineId = orderLineId ?? 0,
        ItemId = item,
        UnitId = unit,
        Quantity = sacks,
        LocationId = 1,
    };

    private static ReceivedLine Nowhere() => new() { PurchaseOrderLineId = 10, ItemId = 1, UnitId = 2, Quantity = 1m };
}
