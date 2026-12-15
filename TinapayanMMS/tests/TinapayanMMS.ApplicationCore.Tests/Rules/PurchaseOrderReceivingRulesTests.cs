using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>Receiving on a purchase order's Receive tab (docs/adr/0027): Auto Fill, what's still to come, each line's price.</summary>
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
    public async Task A_receipt_line_names_an_order_line_of_its_item_and_may_bring_more_than_is_to_come()
    {
        var order = Order();

        Refusal(order, Line(orderLineId: null, sacks: 1m)).Should().Be("Line 1: pick the line of PO-2026-0001 it brings in.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m, item: 2)).Should().Be("Line 1: it isn't the item on that line of PO-2026-0001.");
        Refusal(order, Line(orderLineId: 10, sacks: 2m), Line(orderLineId: 10, sacks: 1.5m)).Should().BeNull("more than was ordered comes, the Receive tab having warned");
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
    public async Task A_receipt_line_keeps_its_order_lines_price_after_discount_in_its_own_unit()
    {
        var order = Order();
        var receipt = new Receipt { Lines = [Line(orderLineId: 10, sacks: 1m), Line(orderLineId: 10, sacks: 2m, factor: 1m)] };

        PurchaseOrderReceivingRules.Check(order, receipt);

        receipt.Lines.Select(l => l.UnitPrice).Should().Equal(1125m, 45m);
        await Task.CompletedTask;
    }

    [Test]
    public async Task What_is_to_come_typed_in_a_unit_it_does_not_divide_into_is_all_of_it()
    {
        foreach (var (received, packs) in new[] { (1m, 3.6667m), (2m, 3.3333m) })
        {
            // 4 packs of 3 ordered, 1 or 2 come: 11 or 10 to come, Auto Fill's 3.6667 or 3.3333 packs.
            var order = new PurchaseOrder
            {
                Number = "PO-2026-0002",
                Lines = [new PurchaseOrderLine { Id = 20, ItemId = 1, UnitId = 3, UomFactor = 3m, Quantity = 4m, StandardQuantity = 12m, ReceivedStandardQuantity = received }],
            };
            var line = Line(orderLineId: 20, sacks: packs, factor: 3m);
            line.StandardQuantity = UnitConversionRules.ToStandard(packs, 3m);

            PurchaseOrderReceivingRules.Check(order, new Receipt { Lines = [line] });

            line.StandardQuantity.Should().Be(12m - received);
        }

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
    public async Task An_order_nothing_accepted_on_stays_placed_and_one_everything_came_on_stays_open()
    {
        PurchaseOrderLine Ordered(decimal received) => new() { StandardQuantity = 100m, ReceivedStandardQuantity = received };

        PurchaseOrderRules.OpenStatus([Ordered(0m), Ordered(0m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.Placed);
        PurchaseOrderRules.OpenStatus([Ordered(0m), Ordered(25m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.PartlyReceived);
        PurchaseOrderRules.OpenStatus([Ordered(100m), Ordered(100m)])
            .Should().Be(Domain.Enums.PurchaseOrderStatus.PartlyReceived, "only Complete Order completes it");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_post_takes_the_lines_it_names_in_order_each_once_or_all_of_them()
    {
        var none = () => PurchaseOrderRules.PostedLines(3, []);
        var past = () => PurchaseOrderRules.PostedLines(3, [1, 3]);
        var before = () => PurchaseOrderRules.PostedLines(3, [-1]);

        PurchaseOrderRules.PostedLines(3, null).Should().Equal(0, 1, 2);
        PurchaseOrderRules.PostedLines(3, [2, 0, 2]).Should().Equal(0, 2);
        none.Should().Throw<BusinessRuleException>().WithMessage("Pick a line to post.");
        past.Should().Throw<BusinessRuleException>().WithMessage("The tab has no line 4 to post. Open the order again.");
        before.Should().Throw<BusinessRuleException>().WithMessage("The tab has no line 0 to post*");
        await Task.CompletedTask;
    }

    private static string? Refusal(PurchaseOrder order, params ReceiptLine[] lines)
    {
        try
        {
            PurchaseOrderReceivingRules.Check(order, new Receipt { Lines = [.. lines] });
            return null;
        }
        catch (BusinessRuleException refused)
        {
            return refused.Message;
        }
    }

    // 4 sacks of flour at 1,250 less 10%, one come already.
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

    private static ReceiptLine Line(int? orderLineId, decimal sacks, int item = 1, bool rejected = false, decimal factor = 25m) => new()
    {
        PurchaseOrderLineId = orderLineId,
        ItemId = item,
        UomFactor = factor,
        Quantity = sacks,
        StandardQuantity = sacks * factor,
        IsRejected = rejected,
    };
}
