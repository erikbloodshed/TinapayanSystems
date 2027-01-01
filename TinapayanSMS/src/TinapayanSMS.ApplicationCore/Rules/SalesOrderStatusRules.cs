using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>
/// A sales order's moves: a Draft is confirmed or cancelled; a Confirmed order is completed or cancelled; Completed and
/// Cancelled are where it ends. Only a draft's customer, dates, products and figures change: a change to a confirmed order
/// is a new order, the old one cancelled, since TinapayanBMS may have planned it already.
/// </summary>
public static class SalesOrderStatusRules
{
    /// <summary>Its customer, dates, products and figures can still change: it's a draft.</summary>
    public static bool CanEdit(SalesOrderStatus status) => status == SalesOrderStatus.Draft;

    /// <summary>Whether an order at <paramref name="from"/> can be saved at <paramref name="to"/>.</summary>
    public static bool CanMove(SalesOrderStatus from, SalesOrderStatus to) => from == to || (from, to) switch
    {
        (SalesOrderStatus.Draft, SalesOrderStatus.Confirmed) => true,
        (SalesOrderStatus.Draft, SalesOrderStatus.Cancelled) => true,
        (SalesOrderStatus.Confirmed, SalesOrderStatus.Completed) => true,
        (SalesOrderStatus.Confirmed, SalesOrderStatus.Cancelled) => true,
        _ => false,
    };

    public static void EnsureCanMove(SalesOrderStatus from, SalesOrderStatus to)
    {
        if (!CanMove(from, to))
        {
            throw new BusinessRuleException($"An order that is {Describe(from)} cannot be made {Describe(to)}.");
        }
    }

    /// <summary>"a draft", "confirmed", "completed", "cancelled".</summary>
    public static string Describe(SalesOrderStatus status) => status switch
    {
        SalesOrderStatus.Draft => "a draft",
        _ => status.ToString().ToLowerInvariant(),
    };

    /// <summary>Whether an order at <paramref name="status"/> is a sale: confirmed or completed, as the reports count them.</summary>
    public static bool IsSale(SalesOrderStatus status) => status is SalesOrderStatus.Confirmed or SalesOrderStatus.Completed;
}
