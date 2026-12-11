using TinapayanBMS.Presentation.Orders;

namespace TinapayanBMS.Components.Printing;

/// <summary>An order's acceptance, or its notice, as the Print dialog's one choice.</summary>
public static class OrderPrintouts
{
    public static PrintChoice For(OrderPrintout order) => new(
        order.IsAccepted ? "Acceptance" : "Not Accepted",
        $"{(order.IsAccepted ? "Acceptance" : "Not accepted")} {order.OrderNumber} {order.PrintedAt:yyyy-MM-dd}",
        builder =>
        {
            builder.OpenComponent<OrderPrintoutSheet>(0);
            builder.AddComponentParameter(1, nameof(OrderPrintoutSheet.Order), order);
            builder.CloseComponent();
        });
}
