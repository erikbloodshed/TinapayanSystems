using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>What materials cost as they leave (docs/adr/0061).</summary>
public class CostRulesTests
{
    private static SupplierItem Price(int id, int supplierId, decimal? price, int? day) =>
        new() { Id = id, SupplierId = supplierId, LastPrice = price, PricedOn = day is { } d ? new DateOnly(2026, 12, d) : null };

    [Test]
    public void An_item_costs_what_was_last_paid_whoever_it_came_from()
    {
        CostRules.LastPaid([Price(1, 1, 1250m, 3), Price(2, 2, 1300m, 9), Price(3, 3, 1100m, null)], 1).Should().Be(1300m, "the latest day's");
        CostRules.LastPaid([Price(1, 1, 1250m, 9), Price(2, 2, 1300m, 9)], 1).Should().Be(1250m, "of one day, its last supplier's");
        CostRules.LastPaid([Price(1, 1, 1250m, 9), Price(2, 2, 1300m, 9)], null).Should().Be(1300m, "else the one listed last");
        CostRules.LastPaid([Price(1, 1, 1250m, 3), Price(2, 2, 0m, 9), Price(3, 3, null, 9)], 2).Should().Be(1250m, "nothing paid is no price");
        CostRules.LastPaid([Price(1, 1, null, null)], 1).Should().BeNull();
    }

    [Test]
    public void A_price_of_a_sack_is_a_cost_of_a_kilo_or_a_gram()
    {
        CostRules.Rescale(1318.75m, 25m, 1m).Should().Be(52.75m);
        CostRules.Rescale(1318.75m, 25_000m, 1m).Should().Be(0.05275m, "4 decimals would make it 0.0528");
        CostRules.Rescale(1000m, 3m, 1m).Should().Be(333.333333m);
        CostRules.Rescale(1318.75m, 25m, 25m).Should().Be(1318.75m);
        CostRules.Amount(62_500m, 0.05275m).Should().Be(3296.88m);
    }
}
