using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>A purchase order as it's kept (docs/adr/0024, 0027): its lines' discounts, an item on two lines, the price check.</summary>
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
    public async Task A_lines_price_after_discount_above_the_one_approved_goes_back_but_a_lower_one_doesnt()
    {
        var approved = Line(price: 100m, discount: 10m, percent: true);
        approved.ApprovedUnitPrice = 90m;

        PurchaseOrderRules.NeedsReapproval([approved]).Should().BeFalse();
        approved.Discount = 5m;
        PurchaseOrderRules.NeedsReapproval([approved]).Should().BeTrue("the discount cut puts the price after it at 95");
        (approved.UnitPrice, approved.Discount) = (105m, 15m);
        PurchaseOrderRules.NeedsReapproval([approved]).Should().BeFalse("a price raised but discounted more is 89.25, below 90");

        var other = Line(price: 50m);
        other.ApprovedUnitPrice = 60m;
        var raised = Line(price: 70m);
        raised.ApprovedUnitPrice = 60m;
        PurchaseOrderRules.NeedsReapproval([other, raised]).Should().BeTrue("each line is checked on its own");
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_is_cancelled_once_raised_until_goods_come()
    {
        Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanCancel).Should().Equal(
            PurchaseOrderStatus.Submitted, PurchaseOrderStatus.Approved, PurchaseOrderStatus.Declined, PurchaseOrderStatus.Placed);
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
