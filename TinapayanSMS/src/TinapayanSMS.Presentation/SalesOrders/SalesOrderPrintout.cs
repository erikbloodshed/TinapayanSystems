using System.Globalization;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Customers;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>A line of a printout's figures: what it is, how much, and whether it's one of the two that matter most.</summary>
public sealed record PrintedFigure(string Label, decimal Amount, bool IsTotal = false);

/// <summary>
/// An order to print: as it was last saved, its totals the ones stored with it and never worked out again, so paper and
/// record agree whatever changes after. It prints as the sales order, with its prices, for the customer; and as the slip
/// that goes with the goods, with none. Neither is an official receipt or invoice, and each says so.
/// </summary>
/// <param name="Order">The order as saved.</param>
/// <param name="PrintedAt">When it's printed.</param>
public sealed record SalesOrderPrintout(SalesOrder Order, DateTime PrintedAt)
{
    /// <summary>At the foot of both: the business's own registered forms are the official ones.</summary>
    public const string NotOfficialText = "This is not an official receipt or invoice.";

    public string Number => Order.Number ?? SalesOrderText.Draft;

    /// <summary>Across a printout that isn't to be acted on: DRAFT or CANCELLED. Null for a confirmed or completed order.</summary>
    public string? Mark => Order.Status switch
    {
        SalesOrderStatus.Draft => "DRAFT",
        SalesOrderStatus.Cancelled => "CANCELLED",
        _ => null,
    };

    /// <summary>Whether there are goods to hand over: the slip is for a confirmed order, or one already completed.</summary>
    public bool HasSlip => Order.Status is SalesOrderStatus.Confirmed or SalesOrderStatus.Completed;

    /// <summary>"Delivery Slip", or "Pickup Slip" for an order the customer comes for.</summary>
    public string SlipTitle => Order.Fulfillment == Fulfillment.Delivery ? "Delivery Slip" : "Pickup Slip";

    public string OrderedText => SalesOrderText.DayText(Order.OrderDate);

    public string NeededText => SalesOrderText.DayText(Order.NeededOn, Order.NeededAt);

    /// <summary>"Delivery to 12 Rizal St.", or "Pickup".</summary>
    public string FulfillmentText => Order.Fulfillment == Fulfillment.Delivery && !string.IsNullOrWhiteSpace(Order.DeliveryAddress)
        ? $"Delivery to {Order.DeliveryAddress}"
        : Order.Fulfillment.ToString();

    public string TermsText => CustomerText.TermsOf(Order.PaymentTermsDays);

    public string PrintedText => SalesOrderText.Stamp(PrintedAt);

    /// <summary>"Senior Citizen: Nena Cruz, ID SC-12345"; null for an order with no card.</summary>
    public string? CardText => Order.ScPwdKind is { } kind
        ? $"{CustomerText.ScPwdKindOf(kind)}: {Order.ScPwdName}, ID {Order.ScPwdIdNumber}"
        : null;

    /// <summary>The order's totals, as the screen has them: what doesn't apply is left out.</summary>
    public IReadOnlyList<PrintedFigure> Totals =>
    [
        new("Gross", Order.Totals.GrossAmount),
        .. Less("Less discounts", Order.Totals.DiscountAmount),
        .. Less("Less VAT", Order.Totals.LessVatAmount),
        .. Less("Less SC/PWD discount", Order.Totals.ScPwdDiscountAmount),
        new("Total", Order.Totals.TotalAmount, IsTotal: true),
        .. Less("Less withholding tax", Order.Totals.WithholdingTaxAmount),
        new("Amount Due", Order.Totals.AmountDue, IsTotal: true),
    ];

    /// <summary>The total split as the BIR asks for it.</summary>
    public IReadOnlyList<PrintedFigure> VatBreakdown =>
    [
        new("VATable sales", Order.Totals.VatableSales),
        new("VAT", Order.Totals.VatAmount),
        new("VAT-exempt sales", Order.Totals.VatExemptSales),
        new("Zero-rated sales", Order.Totals.ZeroRatedSales),
    ];

    public static string QuantityOf(SalesOrderLine line) => line.Quantity.ToString("#,0.##", CultureInfo.CurrentCulture);

    /// <summary>"10%", "SC/PWD", or nothing.</summary>
    public static string DiscountOf(SalesOrderLine line) =>
        line.IsScPwd ? "SC/PWD" : line.DiscountPercent == 0m ? string.Empty : line.DiscountPercent.ToString("0.##", CultureInfo.CurrentCulture) + "%";

    private static IEnumerable<PrintedFigure> Less(string label, decimal amount) => amount == 0m ? [] : [new PrintedFigure(label, -amount)];
}
