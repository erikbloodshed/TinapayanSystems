using AwesomeAssertions;
using CsCheck;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>A purchase order's money (docs/adr/0027, 0042): each line's discount, the scheme's tax on every line, and the figures adding up.</summary>
public class PurchaseOrderTotalsTests
{
    public static IEnumerable<Func<(PricedLine Line, decimal Gross, decimal Net)>> Lines() =>
    [
        () => (new PricedLine(4m, 1250m, 0m, false), 5000m, 5000m),
        () => (new PricedLine(4m, 1250m, 10m, true), 5000m, 4500m),
        () => (new PricedLine(4m, 1250m, 50m, false), 5000m, 4800m),
        () => (new PricedLine(2m, 1250m, 100m, true), 2500m, 0m),
        () => (new PricedLine(3m, 33.335m, 0m, false), 100.01m, 100.01m),
        () => (new PricedLine(3m, 10m, 12.5m, true), 30m, 26.25m),
    ];

    [Test]
    [MethodDataSource(nameof(Lines))]
    public async Task A_lines_amount_is_its_quantity_times_its_price_less_its_discount_to_the_centavo(PricedLine line, decimal gross, decimal net)
    {
        PurchaseOrderTotals.Gross(line).Should().Be(gross);
        PurchaseOrderTotals.Net(line).Should().Be(net);
        await Task.CompletedTask;
    }

    [Test]
    public async Task The_tax_is_the_rate_on_every_lines_amount_after_discount_rounded_once()
    {
        // Three lines of 0.35 each after rounding: 1.05 at 12% is 0.126, so 0.13 rounded once; each line's tax rounded first
        // (0.042, so 0.04) would make 0.12. A line given free adds nothing to it.
        var totals = PurchaseOrderTotals.Of(
            [
                new PricedLine(1m, 0.3472m, 0m, false), new PricedLine(1m, 0.3472m, 0m, false), new PricedLine(1m, 0.3472m, 0m, false),
                new PricedLine(10m, 100m, 100m, true),
            ],
            12m);

        totals.Subtotal.Should().Be(1001.05m);
        totals.Discount.Should().Be(1000m);
        totals.Tax.Should().Be(0.13m);
        totals.Total.Should().Be(1.18m);
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_order_at_no_rate_has_no_tax()
    {
        PricedLine[] lines = [new(2m, 100m, 0m, false)];

        PurchaseOrderTotals.Of(lines, 0m).Should().Be(new OrderTotals(200m, 0m, 0m, 200m));
        PurchaseOrderTotals.Of(lines, 12m).Should().Be(new OrderTotals(200m, 0m, 24m, 224m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task The_price_after_discount_is_kept_to_4_decimals()
    {
        PurchaseOrderTotals.NetUnitPrice(1250m, 10m, isDiscountPercent: true).Should().Be(1125m);
        PurchaseOrderTotals.NetUnitPrice(1250m, 50m, isDiscountPercent: false).Should().Be(1200m);
        PurchaseOrderTotals.NetUnitPrice(10m, 33.333m, isDiscountPercent: true).Should().Be(6.6667m);
        await Task.CompletedTask;
    }

    [Test]
    public async Task Subtotal_less_discount_plus_tax_is_always_the_total() =>
        await Task.Run(() => Gen.Select(
                Gen.Select(Gen.Int[1, 500], Gen.Int[0, 1_000_000], Gen.Int[0, 100], Gen.Bool).Array[1, 8],
                Gen.Int[0, 2000])
            .Sample((lines, rateHundredths) =>
            {
                var priced = lines.Select(l =>
                {
                    var price = l.Item2 / 100m;
                    var discount = l.Item4 ? l.Item3 : Math.Round(price * l.Item3 / 100m, 2, MidpointRounding.AwayFromZero);
                    return new PricedLine(l.Item1 / 4m, price, discount, l.Item4);
                }).ToList();
                var totals = PurchaseOrderTotals.Of(priced, rateHundredths / 100m);

                totals.Total.Should().Be(totals.Subtotal - totals.Discount + totals.Tax);
                (totals.Subtotal - totals.Discount).Should().Be(priced.Sum(PurchaseOrderTotals.Net));
                totals.Discount.Should().BeGreaterThanOrEqualTo(0m);
                totals.Tax.Should().Be(decimal.Round(totals.Tax, 2), "every figure is to the centavo");
            }));
}
