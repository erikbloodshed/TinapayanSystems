namespace TinapayanBMS.Components.Shared;

/// <summary>
/// The screen showing reads what it shows again, as it does when it opens: after each sync from TinapayanRMS (MainLayout),
/// so a recipe changed there shows here, as the WPF app's tab loaded again after a sync. One per page the window loads;
/// every <see cref="ScreenBase{TState}"/> up runs its LoadCommand when asked.
/// </summary>
public sealed class ScreenReloads
{
    /// <summary>Raised on the page's dispatcher, as MainLayout asks from there.</summary>
    public event Action? Requested;

    public void Request() => Requested?.Invoke();
}
