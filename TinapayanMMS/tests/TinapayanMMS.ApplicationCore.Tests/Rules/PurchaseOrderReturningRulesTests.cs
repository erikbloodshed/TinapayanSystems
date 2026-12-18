using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>What goes back on a purchase order's Return tab (docs/adr/0045): what can go back, and from where.</summary>
public class PurchaseOrderReturningRulesTests
{
    private static readonly Dictionary<int, ReceivingItem> Items = new()
    {
        [1] = new ReceivingItem(1, "Flour", true, new Dictionary<int, decimal> { [1] = 1m, [2] = 25m }, "kg"),
    };

    // The Receive tab's line 2 (id 30) brought in 75 kg of lot L1 (id 7) on order line 10; 25 kg of it has gone back.
    private static readonly Dictionary<int, ReturnableLine> Returnable = new()
    {
        [30] = new ReturnableLine(30, 2, 10, 1, 7, "L1", PurchaseOrderReturningRules.Left(75m, 25m)),
    };

    [Test]
    public async Task Goods_go_back_once_something_has_come_and_the_order_keeps_its_step()
    {
        new[] { PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived, PurchaseOrderStatus.Received, PurchaseOrderStatus.ClosedShort, PurchaseOrderStatus.Cancelled }
            .Select(PurchaseOrderReturningRules.CanReturn).Should().Equal(false, true, true, true, false);
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_returned_line_takes_its_item_and_lot_from_its_received_line_and_never_more_than_is_left_of_it()
    {
        ReturnedLine[] back = [Line(30, 20.00004m), Line(30, 30m)];

        PurchaseOrderReturningRules.Normalize(back, Returnable, Items);

        back.Select(l => (l.SortOrder, l.ItemId, l.LotId, l.Quantity)).Should().Equal((1, 1, 7, 20m), (2, 1, 7, 30m));
        Refusal(Line(0, 1m)).Should().Be("Line 1: pick the lot that goes back.");
        Refusal(Line(31, 1m)).Should().Be("Line 1: pick the lot that goes back.");
        Refusal(Line(30, 1m, location: 0)).Should().Be("Line 1: pick the place it goes back from.");
        Refusal(Line(30, 0m)).Should().Be("Line 1: type how much goes back, above 0.");
        Refusal(Line(30, 30m), Line(30, 20.0001m)).Should().Be("Only 50 kg of Flour lot L1 came in on line 2: no more than that goes back.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task What_is_left_of_a_received_line_is_never_below_nothing()
    {
        PurchaseOrderReturningRules.Left(75m, 25m).Should().Be(50m);
        PurchaseOrderReturningRules.Left(75m, 75m).Should().Be(0m);
        PurchaseOrderReturningRules.Left(75m, 100m).Should().Be(0m);
        await Task.CompletedTask;
    }

    private static string? Refusal(params ReturnedLine[] lines)
    {
        try
        {
            PurchaseOrderReturningRules.Normalize(lines, Returnable, Items);
            return null;
        }
        catch (BusinessRuleException refused)
        {
            return refused.Message;
        }
    }

    private static ReturnedLine Line(int receivedLineId, decimal quantity, int location = 1) =>
        new() { ReceivedLineId = receivedLineId, LocationId = location, Quantity = quantity };
}
