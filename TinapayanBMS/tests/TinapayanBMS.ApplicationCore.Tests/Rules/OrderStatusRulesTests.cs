using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class OrderStatusRulesTests
{
    [Test]
    [Arguments(OrderStatus.Received, OrderStatus.Accepted)]
    [Arguments(OrderStatus.Received, OrderStatus.NotAccepted)]
    [Arguments(OrderStatus.Received, OrderStatus.AwaitingAnswer)]
    [Arguments(OrderStatus.AwaitingAnswer, OrderStatus.Received)]
    [Arguments(OrderStatus.AwaitingAnswer, OrderStatus.NotAccepted)]
    [Arguments(OrderStatus.Accepted, OrderStatus.Released)]
    [Arguments(OrderStatus.Accepted, OrderStatus.Replaced)]
    [Arguments(OrderStatus.Released, OrderStatus.Accepted)]
    [Arguments(OrderStatus.Accepted, OrderStatus.Accepted)]
    public void The_sops_moves_are_allowed(OrderStatus from, OrderStatus to) =>
        OrderStatusRules.CanMove(from, to).Should().BeTrue();

    [Test]
    [Arguments(OrderStatus.Accepted, OrderStatus.Received, "The order has been accepted. A change now is a new order: use Change, and it goes through the checks again.")]
    [Arguments(OrderStatus.NotAccepted, OrderStatus.Received, "The order was closed as not accepted. If the customer returns, log it as a new order.")]
    [Arguments(OrderStatus.Replaced, OrderStatus.Accepted, "A change replaced this order: work on the change instead.")]
    [Arguments(OrderStatus.AwaitingAnswer, OrderStatus.Accepted, "An order that is awaiting the customer's answer cannot be made accepted.")]
    [Arguments(OrderStatus.Received, OrderStatus.Released, "An order that is received cannot be made released.")]
    public void Other_moves_are_refused_saying_what_to_do(OrderStatus from, OrderStatus to, string message)
    {
        var refused = () => OrderStatusRules.EnsureCanMove(from, to);

        refused.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    [Test]
    [Arguments(OrderStatus.Received, true)]
    [Arguments(OrderStatus.AwaitingAnswer, true)]
    [Arguments(OrderStatus.Accepted, false)]
    [Arguments(OrderStatus.NotAccepted, false)]
    [Arguments(OrderStatus.Replaced, false)]
    [Arguments(OrderStatus.Released, false)]
    public void Only_an_order_not_yet_accepted_or_closed_can_be_edited(OrderStatus status, bool canEdit) =>
        OrderStatusRules.CanEdit(status).Should().Be(canEdit);

    [Test]
    public void Acceptance_is_refused_while_a_check_fails()
    {
        var refused = () => OrderStatusRules.EnsureCanAccept([new(CheckOutcome.Warning, "Late."), new(CheckOutcome.Failed, "Too much.")]);

        refused.Should().Throw<BusinessRuleException>()
            .WithMessage("It cannot be accepted as ordered. Too much. Offer an alternative, or close it as not accepted.");
    }

    [Test]
    public void Acceptance_waits_for_qa()
    {
        var refused = () => OrderStatusRules.EnsureCanAccept([new(CheckOutcome.NeedsQa, "Refer it to QA.")]);

        refused.Should().Throw<BusinessRuleException>().WithMessage("QA must decide first. Refer it to QA.");
    }

    [Test]
    public void Warnings_dont_stop_acceptance()
    {
        var accepted = () => OrderStatusRules.EnsureCanAccept([new(CheckOutcome.Warning, "Late."), new(CheckOutcome.Passed, "Fine.")]);

        accepted.Should().NotThrow();
    }
}
