using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

/// <summary>TinapayanSOC's, for a store's standing order.</summary>
public class StandingOrderRulesTests
{
    // Monday 30 November 2026 to Sunday 6 December 2026.
    private static readonly DateOnly Monday = new(2026, 11, 30);

    [Test]
    public void Only_its_days_in_the_range_are_made()
    {
        var standing = Standing(OrderDays.Monday | OrderDays.Thursday, start: Monday.AddDays(-30));

        var dates = StandingOrderRules.DatesToMake(standing, Monday, Monday.AddDays(13), new HashSet<DateOnly>());

        dates.Should().Equal(Monday, Monday.AddDays(3), Monday.AddDays(7), Monday.AddDays(10));
    }

    [Test]
    public void Days_already_made_are_skipped()
    {
        var standing = Standing(OrderDays.Weekdays, start: Monday);

        var dates = StandingOrderRules.DatesToMake(standing, Monday, Monday.AddDays(4), new HashSet<DateOnly> { Monday, Monday.AddDays(2) });

        dates.Should().Equal(Monday.AddDays(1), Monday.AddDays(3), Monday.AddDays(4));
    }

    [Test]
    public void It_keeps_within_its_start_and_end()
    {
        var standing = Standing(OrderDays.EveryDay, start: Monday.AddDays(2), end: Monday.AddDays(4));

        var dates = StandingOrderRules.DatesToMake(standing, Monday, Monday.AddDays(6), new HashSet<DateOnly>());

        dates.Should().Equal(Monday.AddDays(2), Monday.AddDays(3), Monday.AddDays(4));
    }

    [Test]
    public void An_inactive_one_makes_nothing()
    {
        var standing = Standing(OrderDays.EveryDay, start: Monday);
        standing.IsActive = false;

        StandingOrderRules.DatesToMake(standing, Monday, Monday.AddDays(6), new HashSet<DateOnly>()).Should().BeEmpty();
    }

    [Test]
    public void A_range_too_long_or_backwards_is_refused()
    {
        var tooLong = () => StandingOrderRules.EnsureValidRange(Monday, Monday.AddDays(StandingOrderRules.MaxRangeDays));
        var longest = () => StandingOrderRules.EnsureValidRange(Monday, Monday.AddDays(StandingOrderRules.MaxRangeDays - 1));
        var backwards = () => StandingOrderRules.EnsureValidRange(Monday, Monday.AddDays(-1));

        tooLong.Should().Throw<BusinessRuleException>().WithMessage("Generate orders for at most 92 days at a time.");
        longest.Should().NotThrow();
        backwards.Should().Throw<BusinessRuleException>().WithMessage("The range's last day cannot be before its first.");
    }

    [Test]
    public void What_it_must_hold_is_asked_for()
    {
        var noStore = Standing(OrderDays.Monday, Monday);
        noStore.StoreId = 0;
        var noDays = Standing(OrderDays.None, Monday);
        var backwards = Standing(OrderDays.Monday, Monday, end: Monday.AddDays(-1));
        var noQuantity = Standing(OrderDays.Monday, Monday);
        noQuantity.Lines[0].Quantity = 0m;

        ((Action)(() => StandingOrderRules.EnsureValid(noStore))).Should().Throw<BusinessRuleException>().WithMessage("Select the store the standing order is for.");
        ((Action)(() => StandingOrderRules.EnsureValid(noDays))).Should().Throw<BusinessRuleException>().WithMessage("Select at least one day of the week.");
        ((Action)(() => StandingOrderRules.EnsureValid(backwards))).Should().Throw<BusinessRuleException>().WithMessage("Its last day cannot be before its first.");
        ((Action)(() => StandingOrderRules.EnsureValid(noQuantity))).Should().Throw<BusinessRuleException>().WithMessage("Each line's quantity must be more than 0.");
    }

    [Test]
    [Arguments(OrderDays.EveryDay, "Every day")]
    [Arguments(OrderDays.Weekdays, "Weekdays")]
    [Arguments(OrderDays.Monday | OrderDays.Thursday, "Mon, Thu")]
    public void Its_days_are_described(OrderDays days, string described) =>
        StandingOrderRules.Describe(days).Should().Be(described);

    [Test]
    public void Its_orders_are_numbered_by_its_name_and_date_within_the_columns_length()
    {
        var standing = Standing(OrderDays.Monday, Monday);
        standing.Name = new string('x', 50);

        StandingOrderRules.OrderNumberFor(Standing(OrderDays.Monday, Monday), Monday).Should().Be("Branch 2 bread 2026-11-30");
        StandingOrderRules.OrderNumberFor(standing, Monday).Should().HaveLength(ProductionOrder.OrderNumberMaxLength).And.EndWith(" 2026-11-30");
    }

    private static StandingOrder Standing(OrderDays days, DateOnly start, DateOnly? end = null) => new()
    {
        StoreId = 1,
        Name = "Branch 2 bread",
        Days = days,
        StartDate = start,
        EndDate = end,
        Lines = [new StandingOrderLine { ProductId = 1, ProductName = "Pandesal", Quantity = 100m }],
    };
}
