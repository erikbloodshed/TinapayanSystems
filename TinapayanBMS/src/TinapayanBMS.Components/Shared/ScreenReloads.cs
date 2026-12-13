using Tinapayan.Shared.Components.Controls;

namespace TinapayanBMS.Components.Shared;

/// <summary>
/// The screen showing reads what it shows again, as it does when it opens: after each sync from TinapayanRMS (MainLayout),
/// so a recipe changed there shows here, as the WPF app's tab loaded again after a sync. One per page the window loads;
/// every <see cref="ScreenBase{TState}"/> up runs its LoadCommand when asked.
/// </summary>
public sealed class ScreenReloads : IScreenReloads
{
    private readonly List<Watcher> _watchers = [];

    /// <summary>Asks every screen up to load again: on the page's dispatcher, as MainLayout asks from there.</summary>
    public void Request()
    {
        foreach (var watcher in _watchers.ToList())
        {
            watcher.Reload();
        }
    }

    public IDisposable Watch(object screen, Action reload)
    {
        var watcher = new Watcher(this, reload);
        _watchers.Add(watcher);
        return watcher;
    }

    private sealed class Watcher(ScreenReloads reloads, Action reload) : IDisposable
    {
        public Action Reload => reload;

        public void Dispose() => reloads._watchers.Remove(this);
    }
}
