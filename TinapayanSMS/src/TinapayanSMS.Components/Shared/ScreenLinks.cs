namespace TinapayanSMS.Components.Shared;

/// <summary>
/// One screen's request answered by the window, whatever screen shows by the time it comes. One per page the window loads,
/// started by the layout. As TinapayanRMS's. TinapayanSMS's screens ask nothing of another yet: a sales order's printout
/// will come through here, as TinapayanBMS's printouts do.
/// </summary>
public sealed class ScreenLinks : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }
}
