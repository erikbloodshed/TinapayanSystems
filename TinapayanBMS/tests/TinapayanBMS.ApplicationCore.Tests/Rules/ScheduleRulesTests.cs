using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class ScheduleRulesTests
{
    [Test]
    public void A_forms_number_is_its_series_year_and_four_figures() =>
        ScheduleRules.FormNumber("PS", 2026, 7).Should().Be("PS-2026-0007");

    [Test]
    public void A_schedule_is_in_whole_batches()
    {
        var refused = () => ScheduleRules.EnsureValid(new SavedPlan { HalfBatches = true });

        refused.Should().Throw<BusinessRuleException>().WithMessage("A plan made from orders is made in whole batches only: clear Half batches.");
    }

    [Test]
    public void Whoever_prepared_it_doesnt_approve_it()
    {
        var plan = Schedule();

        var refused = () => ScheduleRules.EnsureCanApprove(plan, " ana REYES ");
        var approved = () => ScheduleRules.EnsureCanApprove(plan, "Ben Cruz");

        refused.Should().Throw<BusinessRuleException>().WithMessage("ana REYES prepared the schedule, so another person approves it*");
        approved.Should().NotThrow();
    }

    [Test]
    public void Approval_needs_a_schedule_its_preparer_and_an_approver_and_comes_once()
    {
        ((Action)(() => ScheduleRules.EnsureCanApprove(new SavedPlan { PreparedBy = "Ana" }, "Ben"))).Should().Throw<BusinessRuleException>()
            .WithMessage("Only a plan made from orders is a Production Schedule to approve.");
        ((Action)(() => ScheduleRules.EnsureCanApprove(Schedule(preparedBy: null), "Ben"))).Should().Throw<BusinessRuleException>()
            .WithMessage("Specify who prepared the schedule, and save it, before it is approved.");
        ((Action)(() => ScheduleRules.EnsureCanApprove(Schedule(), " "))).Should().Throw<BusinessRuleException>()
            .WithMessage("Specify who approves the schedule: the Production Supervisor.");
        var approved = Schedule();
        approved.ApprovedAt = new DateTime(2026, 11, 30, 10, 0, 0);
        ((Action)(() => ScheduleRules.EnsureCanApprove(approved, "Ben"))).Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 is approved already.");
        ((Action)(() => ScheduleRules.EnsureCanRevise(Schedule()))).Should().Throw<BusinessRuleException>()
            .WithMessage("Only an approved schedule is revised: a draft can be changed as it is.");
    }

    [Test]
    public void What_an_approved_schedule_makes_is_its_day_orders_and_lines_not_its_results()
    {
        var saved = Schedule();
        var results = Schedule();
        results.Lines[0].MadeUnits = 40m;
        results.Name = "Renamed";
        var units = Schedule();
        units.Lines[0].Units = 50m;
        var oven = Schedule();
        oven.Lines[0].LineOrOven = "Oven 2";
        var orders = Schedule();
        orders.Orders.Add(new SavedPlanOrder { ProductionOrderId = 9 });

        ScheduleRules.ChangesWhatsMade(saved, results).Should().BeFalse();
        ScheduleRules.ChangesWhatsMade(saved, units).Should().BeTrue();
        ScheduleRules.ChangesWhatsMade(saved, oven).Should().BeTrue();
        ScheduleRules.ChangesWhatsMade(saved, orders).Should().BeTrue();
    }

    [Test]
    public void Orders_are_combined_into_each_products_total_in_the_order_they_first_come()
    {
        ProductionOrder[] orders =
        [
            Order((2, "Ube Roll", 30m), (1, "Pandesal", 100m)),
            Order((1, "Pandesal", 50m)),
        ];

        ConsolidationRules.Combine(orders).Should().Equal(new ConsolidatedLine(2, "Ube Roll", 30m), new ConsolidatedLine(1, "Pandesal", 150m));
    }

    private static SavedPlan Schedule(string? preparedBy = "Ana Reyes") => new()
    {
        Name = "Saturday",
        ScheduleNumber = "PS-2026-0001",
        PreparedBy = preparedBy,
        MakeOn = new DateOnly(2026, 12, 5),
        Lines = [new SavedPlanLine { ProductId = 1, ProductName = "Pandesal", Units = 40m, Shift = "AM" }],
        Orders = [new SavedPlanOrder { ProductionOrderId = 3 }],
    };

    private static ProductionOrder Order(params (int Id, string Name, decimal Quantity)[] lines) => new()
    {
        Lines = [.. lines.Select((l, i) => new ProductionOrderLine { SortOrder = i, ProductId = l.Id, ProductName = l.Name, Quantity = l.Quantity })],
    };
}
