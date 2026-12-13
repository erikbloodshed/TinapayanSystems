using Tinapayan.Shared.Components.Controls;

namespace TinapayanMMS.Components.Pages.Settings;

/// <summary>Settings' tabs, in the order the dialog lists them (SettingsDialog).</summary>
public enum SettingsSection
{
    UnitsOfMeasure,
    Categories,
    Locations,
    Departments,
    Stores,
    Printing,
    Keyboard,
    MyAccount,
    Users,
    Server,
    TinapayanRms,
    Data,
}

/// <summary>
/// The Settings dialog (SettingsDialog, over the screen): whether it's open, and on which tab. The activity bar's gear, the
/// backup reminder's Choose a Folder and the Vim keys' :settings open it. The screen it was opened over stays as it was,
/// unsaved edits and all, and reads again what Settings may have changed once it has closed (<see cref="OnClosed"/>). One per
/// page the window loads.
/// </summary>
public sealed class SettingsSections : ISettingsDialog
{
    /// <summary>The tab Settings opens on when nothing asks for another: the first SettingsDialog lists.</summary>
    public static SettingsSection FirstSection { get; set; } = SettingsSection.MyAccount;

    private readonly List<Follower> _followers = [];

    /// <summary>Whether the closing under way was a move to another address.</summary>
    private bool _movedOn;

    /// <summary>Raised when the dialog opens, closes or shows another tab.</summary>
    public event Action? Changed;

    /// <summary>The tab the dialog shows; null while it's closed.</summary>
    public SettingsSection? Showing { get; private set; }

    /// <summary>
    /// Opens the dialog on <paramref name="section"/>, or shows that tab when it's open. With none given it opens on the
    /// first, and stays as it is when it's open.
    /// </summary>
    public void Open(SettingsSection? section = null)
    {
        var showing = section ?? Showing ?? FirstSection;
        if (Showing == showing)
        {
            return;
        }

        Showing = showing;
        Changed?.Invoke();
    }

    /// <summary>Closes the dialog: its ✕, or with <paramref name="movedOn"/> a move to another address.</summary>
    public void Close(bool movedOn = false)
    {
        if (Showing is null)
        {
            return;
        }

        Showing = null;
        _movedOn = movedOn;
        Changed?.Invoke();
    }

    /// <summary>
    /// Runs <paramref name="load"/>, a screen's load, each time the dialog has closed, until what's returned is disposed: the
    /// screen picks up what was changed in Settings as it did when it was come back to. The screen a move has just opened
    /// isn't told of the closing that move made, as it has just loaded.
    /// </summary>
    public IDisposable OnClosed(Func<Task> load)
    {
        var follower = new Follower(this, load, Showing is not null);
        _followers.Add(follower);
        return follower;
    }

    /// <summary>Tells the screens the dialog has closed: SettingsDialog's, once it's drawn closed and its tab has gone.</summary>
    public Task TellClosedAsync()
    {
        var loads = _followers.Where(f => !(_movedOn && f.CameWhileOpen)).Select(f => f.Load).ToList();
        _movedOn = false;
        foreach (var follower in _followers)
        {
            follower.CameWhileOpen = false;
        }

        return Task.WhenAll(loads.Select(load => load()));
    }

    private sealed class Follower(SettingsSections sections, Func<Task> load, bool cameWhileOpen) : IDisposable
    {
        public Func<Task> Load => load;

        /// <summary>Whether it's a screen first shown while the dialog was open.</summary>
        public bool CameWhileOpen { get; set; } = cameWhileOpen;

        public void Dispose() => sections._followers.Remove(this);
    }
}
