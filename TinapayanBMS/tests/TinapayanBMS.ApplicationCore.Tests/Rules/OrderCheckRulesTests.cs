using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class OrderCheckRulesTests
{
    private const int UbeRoll = 1;
    private const int CreamPuff = 2;

    private static readonly DateTime Received = new(2026, 11, 30, 9, 0, 0);

    [Test]
    public void An_order_of_listed_products_with_no_rules_passes()
    {
        var checks = OrderCheckRules.Check(Order((UbeRoll, 40m)), Data());

        checks.Should().ContainSingle().Which.Should().Be(new OrderCheck(CheckOutcome.Passed, "Every check passed."));
        OrderCheckRules.FirstBlocking(checks).Should().BeNull();
    }

    [Test]
    public void An_order_with_no_lines_fails()
    {
        var checks = OrderCheckRules.Check(Order(), Data());

        checks.Should().ContainSingle().Which.Should().Be(new OrderCheck(CheckOutcome.Failed, "Add the products ordered."));
    }

    [Test]
    public void A_product_not_on_the_current_list_fails()
    {
        var order = Order((99, 10m));
        order.Lines[0].ProductName = "Old Bun";

        var checks = OrderCheckRules.Check(order, Data());

        checks.Should().ContainSingle().Which.Outcome.Should().Be(CheckOutcome.Failed);
        checks[0].Text.Should().StartWith("Old Bun is not on the current product list.");
    }

    [Test]
    public void Too_little_notice_fails_and_says_when_it_can_be_ready()
    {
        var order = Order((UbeRoll, 40m));
        order.NeededOn = new DateOnly(2026, 12, 1);
        order.NeededAt = new TimeOnly(8, 0);

        var checks = OrderCheckRules.Check(order, Data(rules: [new ProductRule { RmsProductId = UbeRoll, MinimumNoticeHours = 48 }]));

        var check = checks.Should().ContainSingle().Which;
        check.Outcome.Should().Be(CheckOutcome.Failed);
        check.Text.Should().StartWith("Ube Roll needs at least 48 hours of notice. The earliest it can be ready is ");
    }

    [Test]
    public void Enough_notice_passes()
    {
        var order = Order((UbeRoll, 40m));
        order.NeededOn = new DateOnly(2026, 12, 2);
        order.NeededAt = new TimeOnly(9, 0);

        var checks = OrderCheckRules.Check(order, Data(rules: [new ProductRule { RmsProductId = UbeRoll, MinimumNoticeHours = 48 }]));

        checks.Should().ContainSingle().Which.Outcome.Should().Be(CheckOutcome.Passed);
    }

    [Test]
    public void The_days_total_over_capacity_fails_and_says_how_many_can_still_be_accepted()
    {
        var checks = OrderCheckRules.Check(
            Order((UbeRoll, 30m), (UbeRoll, 20m)),
            Data(rules: [new ProductRule { RmsProductId = UbeRoll, DailyCapacity = 200m }], accepted: new() { [UbeRoll] = 160m }));

        var check = checks.Should().ContainSingle().Which;
        check.Outcome.Should().Be(CheckOutcome.Failed);
        check.Text.Should().StartWith("Ube Roll: 210 on ").And.EndWith("over the 200 the business can make in a day. 40 can still be accepted, or split the delivery.");
    }

    [Test]
    public void A_full_day_says_none_can_still_be_accepted()
    {
        var checks = OrderCheckRules.Check(
            Order((UbeRoll, 1m)),
            Data(rules: [new ProductRule { RmsProductId = UbeRoll, DailyCapacity = 200m }], accepted: new() { [UbeRoll] = 200m }));

        checks.Should().ContainSingle().Which.Text.Should().EndWith("None can still be accepted that day: offer another day.");
    }

    [Test]
    public void A_high_risk_product_within_qas_limits_is_a_warning_naming_them()
    {
        var rule = HighRisk();

        var checks = OrderCheckRules.Check(Order((CreamPuff, 50m)), Data(rules: [rule]));

        var check = checks.Should().ContainSingle().Which;
        check.Outcome.Should().Be(CheckOutcome.Warning);
        check.Text.Should().Be(
            "Cream Puff is high-risk: check it against QA's limits: at most 6 hours from production to the customer; held at 0–5 °C; "
            + "chiller space 1 tray per 12; moved by chilled van. Refer it to QA if it is outside one.");
        OrderCheckRules.FirstBlocking(checks).Should().BeNull();
    }

    [Test]
    public void A_high_risk_product_over_qas_most_a_day_needs_qa()
    {
        var checks = OrderCheckRules.Check(Order((CreamPuff, 150m)), Data(rules: [HighRisk()]));

        var check = checks.Should().ContainSingle().Which;
        check.Outcome.Should().Be(CheckOutcome.NeedsQa);
        check.Text.Should().EndWith("over QA's 100 a day: refer it to QA.");
        OrderCheckRules.FirstBlocking(checks).Should().Be(check);
    }

    [Test]
    [Arguments(QaDecision.Accept, CheckOutcome.Passed)]
    [Arguments(QaDecision.AcceptWithConditions, CheckOutcome.Passed)]
    [Arguments(QaDecision.Decline, CheckOutcome.Failed)]
    public void Qas_decision_settles_a_high_risk_product_over_its_limit(QaDecision decision, CheckOutcome outcome)
    {
        var order = Order((CreamPuff, 150m));
        order.QaDecision = decision;
        order.QaDecidedBy = "Ana";
        order.QaConditions = "Chilled transport";

        var checks = OrderCheckRules.Check(order, Data(rules: [HighRisk()]));

        checks.Should().ContainSingle().Which.Outcome.Should().Be(outcome);
        checks[0].Text.Should().Contain("(Ana)");
    }

    [Test]
    public void An_order_received_after_the_cut_off_the_day_before_is_a_warning()
    {
        var order = Order((UbeRoll, 10m));
        order.ReceivedAt = new DateTime(2026, 11, 30, 16, 0, 0);
        order.NeededOn = new DateOnly(2026, 12, 1);

        var checks = OrderCheckRules.Check(order, Data(cutOff: new TimeOnly(15, 0)));

        checks.Should().ContainSingle().Which.Outcome.Should().Be(CheckOutcome.Warning);
        checks[0].Text.Should().EndWith("cut-off the day before: it goes into the next production cycle unless the Production Supervisor agrees.");
    }

    [Test]
    public void An_order_received_before_the_cut_off_passes()
    {
        var order = Order((UbeRoll, 10m));
        order.ReceivedAt = new DateTime(2026, 11, 30, 14, 0, 0);
        order.NeededOn = new DateOnly(2026, 12, 1);

        var checks = OrderCheckRules.Check(order, Data(cutOff: new TimeOnly(15, 0)));

        checks.Should().ContainSingle().Which.Outcome.Should().Be(CheckOutcome.Passed);
    }

    [Test]
    public void An_order_needed_before_it_was_received_fails()
    {
        var order = Order((UbeRoll, 10m));
        order.NeededOn = new DateOnly(2026, 11, 29);

        var checks = OrderCheckRules.Check(order, Data());

        checks.Should().ContainSingle().Which.Outcome.Should().Be(CheckOutcome.Failed);
    }

    private static ProductRule HighRisk() => new()
    {
        RmsProductId = CreamPuff, IsHighRisk = true, MaxPerDay = 100m, MaxHoursToCustomer = 6, HoldingTemperature = "0–5 °C",
        ChillerSpace = "1 tray per 12", TransportNeeds = "chilled van",
    };

    private static ProductionOrder Order(params (int ProductId, decimal Quantity)[] lines) => new()
    {
        Kind = OrderKind.Replenishment,
        StoreId = 1,
        OrderNumber = "R-1",
        ReceivedAt = Received,
        NeededOn = new DateOnly(2026, 12, 5),
        Lines =
        [
            .. lines.Select(l => new ProductionOrderLine { ProductId = l.ProductId, ProductName = l.ProductId == UbeRoll ? "Ube Roll" : "Cream Puff", Quantity = l.Quantity }),
        ],
    };

    private static OrderCheckData Data(ProductRule[]? rules = null, Dictionary<int, decimal>? accepted = null, TimeOnly? cutOff = null) => new(
        new Dictionary<int, string> { [UbeRoll] = "Ube Roll", [CreamPuff] = "Cream Puff" },
        (rules ?? []).ToDictionary(r => r.RmsProductId),
        accepted ?? [],
        cutOff);
}
