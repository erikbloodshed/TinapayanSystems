using TinapayanSMS.Components.Printing;
using TinapayanSMS.Presentation.SalesOrders;

namespace TinapayanSMS.Components.Shared;

/// <summary>
/// One screen's request answered by the window, whatever screen shows by the time it comes: a sales order's Print opens the
/// Print dialog (PrintPreviews). One per page the window loads, started by the layout. As TinapayanRMS's and TinapayanBMS's.
/// </summary>
public sealed class ScreenLinks : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    public ScreenLinks(SalesOrdersState orders, PrintPreviews previews) =>
        _subscriptions.Add(orders.PrintRequests.Subscribe(printout => previews.Show(SalesOrderPrintouts.For(printout))));

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }
}
