using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>Receiving on a purchase order's Receive tab (docs/adr/0027): Auto Fill, what's still to come, each line's price.</summary>
public class PurchaseOrderReceivingRulesTests
{
    private static readonly Dictionary<int, ReceivingItem> Items = new()
    {
        [1] = new ReceivingItem(1, "Flour", true, new Dictionary<int, decimal> { [1] = 1m, [2] = 25m }, "kg"),
        [2] = new ReceivingItem(2, "Sugar", false, new Dictionary<int, decimal> { [1] = 1m }, "kg"),
    };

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
    public async Task A_receipt_line_names_an_order_line_of_its_item_and_what_is_accepted_stays_within_what_is_to_come()
    {
        var order = Order();

        Refusal(order, Line(orderLineId: null, sacks: 1m)).Should().Be("Line 1: pick the line of PO-2026-0001 it brings in.");
        Refusal(order, Line(orderLineId: 10, sacks: 1m, item: 2)).Should().Be("Line 1: it isn't the item on that line of PO-2026-0001.");
        Refusal(order, Line(orderLineId: 10, sacks: 2m), Line(orderLineId: 10, sacks: 1.5m)).Should().Be(
            "Only 3 of the 4 of Flour ordered are still to come on PO-2026-0001. Receive what's over as a delivery with no order (Receiving).");
        Refusal(order, Line(orderLineId: 10, sacks: 3m), Line(orderLineId: 10, sacks: 5m, rejected: true)).Should().BeNull("rejected goods don't come in");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_receipt_line_keeps_its_order_lines_price_after_discount_in_its_own_unit()
    {
        var order = Order();
        var receipt = new Receipt { Lines = [Line(orderLineId: 10, sacks: 1m), Line(orderLineId: 10, sacks: 2m, factor: 1m)] };

        PurchaseOrderReceivingRules.Check(order, receipt, Items);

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

            PurchaseOrderReceivingRules.Check(order, new Receipt { Lines = [line] }, Items);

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
    public async Task An_order_nothing_accepted_on_stays_placed()
    {
        PurchaseOrderLine Ordered(decimal received) => new() { StandardQuantity = 100m, ReceivedStandardQuantity = received };

        PurchaseOrderRules.StatusAfterReceiving([Ordered(0m), Ordered(0m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.Placed);
        PurchaseOrderRules.StatusAfterReceiving([Ordered(0m), Ordered(25m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.PartlyReceived);
        PurchaseOrderRules.StatusAfterReceiving([Ordered(100m), Ordered(100m)]).Should().Be(Domain.Enums.PurchaseOrderStatus.Received);
        await Task.CompletedTask;
    }

    private static string? Refusal(PurchaseOrder order, params ReceiptLine[] lines)
    {
        try
        {
            PurchaseOrderReceivingRules.Check(order, new Receipt { Lines = [.. lines] }, Items);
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
