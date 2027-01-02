using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

/// <summary>What a month's costs can hold, and the costing percentages they come to.</summary>
public class MonthlyCostRulesTests
{
    private static MonthlyCost November() => new()
    {
        Month = new(2026, 11, 1), IngredientsUsed = 500_000m, LaborCost = 150_000m, OverheadCost = 100_000m, AdministrativeCost = 60_000m,
    };

    [Test]
    public void The_percentages_are_of_the_ingredients_as_costing_prices_them_buffered_and_before_wastage()
    {
        var measured = MonthlyCostRules.Measure([November()], costBufferPercent: 10m, wastagePercent: 3m)!.Value;

        Math.Round(measured.Labor, 4).Should().Be(28.0909m);
        Math.Round(measured.Overhead, 4).Should().Be(18.7273m);
        Math.Round(measured.Administrative, 4).Should().Be(11.2364m);
    }

    [Test]
    public void Products_costed_at_the_measured_percentages_recover_the_months_costs()
    {
        var measured = MonthlyCostRules.Measure([November()], 10m, 3m)!.Value;

        // The month's recipes as costing has them: what was used less what was wasted, at buffered prices.
        var costed = 500_000m / 1.03m * 1.10m;
        Math.Round(CostingRules.CalculateCostFromSubRecipePercent(costed, measured.Labor), 2).Should().Be(150_000m);
        Math.Round(CostingRules.CalculateCostFromSubRecipePercent(costed, measured.Overhead), 2).Should().Be(100_000m);
        Math.Round(CostingRules.CalculateCostFromSubRecipePercent(costed, measured.Administrative), 2).Should().Be(60_000m);
    }

    [Test]
    public void Several_months_are_measured_by_their_totals_so_a_larger_one_counts_for_more()
    {
        var small = new MonthlyCost { Month = new(2026, 10, 1), IngredientsUsed = 100_000m, LaborCost = 50_000m, OverheadCost = 0m, AdministrativeCost = 0m };
        var large = new MonthlyCost { Month = new(2026, 9, 1), IngredientsUsed = 300_000m, LaborCost = 30_000m, OverheadCost = 0m, AdministrativeCost = 0m };

        MonthlyCostRules.Measure([small, large], 0m, 0m)!.Value.Labor.Should().Be(20m, "80,000 of 400,000, not the 30% their own percentages average");
    }

    [Test]
    public void With_no_ingredients_there_is_nothing_to_measure()
    {
        MonthlyCostRules.Measure([], 10m, 3m).Should().BeNull();
        MonthlyCostRules.Measure([new MonthlyCost { Month = new(2026, 11, 1), LaborCost = 5m }], 10m, 3m).Should().BeNull();
    }

    [Test]
    public void An_included_month_needs_every_cost_and_one_left_out_can_wait_for_them()
    {
        MonthlyCostRules.EnsureValid(November());

        var unknown = November();
        unknown.OverheadCost = null;
        Refusal(unknown).WithMessage("Enter every cost of Nov 2026, or clear its Include box.");
        unknown.IsIncluded = false;
        MonthlyCostRules.EnsureValid(unknown);

        var noIngredients = November();
        noIngredients.IngredientsUsed = 0m;
        Refusal(noIngredients).WithMessage("Enter every cost of Nov 2026, or clear its Include box.");

        var noOverhead = November();
        noOverhead.OverheadCost = 0m;
        MonthlyCostRules.EnsureValid(noOverhead);
    }

    [Test]
    public void A_month_with_none_picked_or_a_negative_cost_is_refused()
    {
        Refusal(new MonthlyCost { IngredientsUsed = 1m }).WithMessage("Month is required.");

        var negative = November();
        (negative.IsIncluded, negative.LaborCost) = (false, -1m);
        Refusal(negative).WithMessage("The costs of Nov 2026 cannot be negative.");

        var midMonth = November();
        midMonth.Month = new(2026, 11, 15);
        Refusal(midMonth);
    }

    private static AwesomeAssertions.Specialized.ExceptionAssertions<BusinessRuleException> Refusal(MonthlyCost cost) =>
        ((Action)(() => MonthlyCostRules.EnsureValid(cost))).Should().Throw<BusinessRuleException>();
}
