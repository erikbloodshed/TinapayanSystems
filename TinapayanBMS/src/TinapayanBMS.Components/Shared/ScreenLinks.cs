using TinapayanBMS.Components.Printing;
using TinapayanBMS.Presentation.Prepare;

namespace TinapayanBMS.Components.Shared;

/// <summary>
/// One screen's request answered by the window, whatever screen shows by the time it comes: Record Packs, and Prepare's
/// Print, open the Print dialog on the session's weighing sheet and labels. One per page the window loads, started by the
/// layout. As TinapayanRMS's; Plan's Weigh this Plan and its printout join it with the Plan screen.
/// </summary>
public sealed class ScreenLinks : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    public ScreenLinks(PrepareState prepare, PrintPreviews previews)
    {
        _subscriptions.Add(prepare.PrintRequests.Subscribe(session => previews.Show(SessionPrintouts.For(session))));
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }
}
