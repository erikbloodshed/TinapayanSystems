using Microsoft.AspNetCore.Components;
using TinapayanSMS.Presentation.SalesOrders;

namespace TinapayanSMS.Components.Printing;

/// <summary>What the Print dialog offers for a sales order: the order, and the slip for its goods once there are any to hand over.</summary>
public static class SalesOrderPrintouts
{
    public static IReadOnlyList<PrintChoice> For(SalesOrderPrintout printout)
    {
        var order = new PrintChoice(
            "Sales Order", printout.Order.Number is { } number ? $"Sales Order {number}" : $"Sales Order draft {printout.Order.CustomerName}", Draw<SalesOrderSheet>(printout));
        return printout.HasSlip ? [order, new PrintChoice(printout.SlipTitle, $"{printout.SlipTitle} {printout.Number}", Draw<DeliverySlip>(printout))] : [order];
    }

    private static RenderFragment Draw<TSheet>(SalesOrderPrintout printout)
        where TSheet : IComponent => builder =>
    {
        builder.OpenComponent<TSheet>(0);
        builder.AddComponentParameter(1, nameof(SalesOrderSheet.Printout), printout);
        builder.CloseComponent();
    };
}
