using System.Reactive.Disposables;
using Tinapayan.Shared.Components.Controls;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.Components.Shared;

/// <summary>
/// A page that shows what other PCs change: while it's up it loads again after a change to any of <see cref="ReloadsOn"/>, made
/// on any PC (docs/adr/0005).
/// </summary>
public interface IReloadsOnChanges
{
    IReadOnlyCollection<ChangeArea> ReloadsOn { get; }
}

/// <summary>
/// Tells such a page to load again as the server says a change was made. The line coming back after a break loads it again too,
/// as it may have missed one.
/// </summary>
public sealed class ChangeReloads(IChangeNotices notices) : IScreenReloads
{
    public IDisposable Watch(object screen, Action reload)
    {
        if (screen is not IReloadsOnChanges { ReloadsOn: { Count: > 0 } areas })
        {
            return Disposable.Empty;
        }

        notices.Changed += OnChanged;
        notices.Reconnected += reload;
        return Disposable.Create(() =>
        {
            notices.Changed -= OnChanged;
            notices.Reconnected -= reload;
        });

        void OnChanged(ChangeArea area, long id)
        {
            if (areas.Contains(area))
            {
                reload();
            }
        }
    }
}
