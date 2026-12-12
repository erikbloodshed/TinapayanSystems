using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// How an order moves through SOP-PRD-001 (steps 1–4 and 17), as SOC's order statuses did for its own. Received: being
/// checked. Then accepted, not accepted with a reason, or an alternative offered (AwaitingAnswer) until the customer
/// answers: agreed takes it back to Received with the lines changed to the alternative, refused closes it as not accepted.
/// An accepted order is released once its Batch Sheets come back from the line, or replaced by a change made after
/// acceptance, which the SOP treats as a new order.
/// </summary>
public static class OrderStatusRules
{
    /// <summary>Whether its store, dates and lines can still change: only before it's accepted or closed.</summary>
    public static bool CanEdit(OrderStatus status) => status is OrderStatus.Received or OrderStatus.AwaitingAnswer;

    /// <summary>Whether <paramref name="from"/> can go to <paramref name="to"/>.</summary>
    public static bool CanMove(OrderStatus from, OrderStatus to) => (from, to) switch
    {
        (OrderStatus.Received, OrderStatus.Accepted or OrderStatus.NotAccepted or OrderStatus.AwaitingAnswer) => true,
        (OrderStatus.AwaitingAnswer, OrderStatus.Received or OrderStatus.NotAccepted) => true,
        (OrderStatus.Accepted, OrderStatus.Released or OrderStatus.Replaced) => true,
        (OrderStatus.Released, OrderStatus.Accepted) => true,
        _ => from == to,
    };

    /// <summary>Refuses a move the SOP doesn't make, in words that say what can be done instead.</summary>
    public static void EnsureCanMove(OrderStatus from, OrderStatus to)
    {
        if (CanMove(from, to))
        {
            return;
        }

        throw new BusinessRuleException(from switch
        {
            OrderStatus.Accepted when to is OrderStatus.Received or OrderStatus.AwaitingAnswer or OrderStatus.NotAccepted =>
                "The order has been accepted. A change now is a new order: use Change, and it goes through the checks again.",
            OrderStatus.NotAccepted => "The order was closed as not accepted. If the customer comes back, log it as a new order.",
            OrderStatus.Replaced => "A change replaced this order: work on the change instead.",
            OrderStatus.Released => "The order has been released.",
            _ => $"An order that's {Describe(from)} can't be made {Describe(to)}.",
        });
    }

    /// <summary>Refuses acceptance while a check fails or waits for QA (controls C1 and C2).</summary>
    public static void EnsureCanAccept(IReadOnlyList<OrderCheck> checks)
    {
        if (OrderCheckRules.FirstBlocking(checks) is { } blocking)
        {
            throw new BusinessRuleException(blocking.Outcome == CheckOutcome.NeedsQa
                ? $"QA must decide first. {blocking.Text}"
                : $"It can't be accepted as ordered. {blocking.Text} Offer an alternative, or close it as not accepted.");
        }
    }

    /// <summary>The status as the screens write it.</summary>
    public static string Describe(OrderStatus status) => status switch
    {
        OrderStatus.Received => "received",
        OrderStatus.AwaitingAnswer => "awaiting the customer's answer",
        OrderStatus.Accepted => "accepted",
        OrderStatus.NotAccepted => "not accepted",
        OrderStatus.Replaced => "replaced by a change",
        OrderStatus.Released => "released",
        _ => status.ToString(),
    };
}
