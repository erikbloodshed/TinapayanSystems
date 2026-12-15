using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>A purchase order as it's kept (docs/adr/0024, 0027, 0041): its lines' discounts, an item on two lines, its steps.</summary>
public class PurchaseOrderRulesTests
{
    private static readonly Dictionary<int, ReceivingItem> Items = new()
    {
        [1] = new ReceivingItem(1, "Flour", true, new Dictionary<int, decimal> { [1] = 1m, [2] = 25m }, "kg"),
    };

    [Test]
    public async Task An_item_may_be_on_two_lines_a_free_one_among_them()
    {
        var order = Order(Line(price: 1250m), Line(price: 1250m, discount: 100m, percent: true));

        PurchaseOrderRules.Normalize(order, Items);

        order.Lines.Select(l => l.SortOrder).Should().Equal(1, 2);
        PurchaseOrderTotals.Of(order).Total.Should().Be(2500m, "two sacks bought, two given free");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_price_is_from_0_to_its_most_and_a_discount_from_0_to_100_percent_or_to_the_price()
    {
        Refusal(Line(price: 100m, discount: -1m)).Should().Be("Line 1: a discount can't be below 0.");
        Refusal(Line(price: 100m, discount: 100.01m, percent: true)).Should().Be("Line 1: a discount can't be above 100%.");
        Refusal(Line(price: 100m, discount: 100.01m)).Should().Be("Line 1: a discount off each unit can't be above its price.");
        Refusal(Line(price: 100m, discount: 100m)).Should().BeNull("a line given free is an amount off as big as its price");
        Refusal(Line(price: -1m)).Should().Be("Line 1: a price can't be below 0.");
        Refusal(Line(price: PurchaseOrderRules.MaxPrice + 1m)).Should().Be("Line 1: a price can't be above 9,999,999,999.");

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
    public async Task An_open_orders_lines_change_until_a_receipt_is_posted_and_its_prices_while_its_open()
    {
        PurchaseOrderRules.CanEditLines(PurchaseOrderStatus.Placed, anyReceiptPosted: false).Should().BeTrue();
        PurchaseOrderRules.CanEditLines(PurchaseOrderStatus.Placed, anyReceiptPosted: true).Should().BeFalse("a posted receipt names its lines, all rejected or not");
        PurchaseOrderRules.CanEditLines(PurchaseOrderStatus.PartlyReceived, anyReceiptPosted: true).Should().BeFalse();
        Enum.GetValues<PurchaseOrderStatus>().Select(PurchaseOrderRules.Now).Distinct().Where(PurchaseOrderRules.CanEditPrices).Should().Equal(
            PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived);
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_is_cancelled_while_open_until_goods_come()
    {
        Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanCancel).Should().Equal(PurchaseOrderStatus.Placed);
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
