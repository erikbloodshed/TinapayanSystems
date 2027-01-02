using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;

namespace Tinapayan.Shared.Components.Settings;

/// <summary>
/// The Settings dialog (SettingsDialog, over the screen): the app's pages, whether it's open, and on which. The activity
/// bar's gear, the backup reminder's Choose a Folder and the Vim keys' :settings open it. The screen it was opened over stays
/// as it was, unsaved edits and all, and reads again what Settings may have changed once it has closed (<see cref="OnClosed"/>).
/// A page whose fields have unsaved changes (<see cref="Form"/>) isn't left without asking, whether for another page, by
/// closing Settings, by a move to another address or by closing the window. One per page the window loads.
/// </summary>
/// <param name="pages">The app's pages, in the order they're listed: an entry is where the first of its pages is.</param>
/// <param name="services">The page's services, for what's listed for whoever is signed in.</param>
/// <param name="confirmations">The page's questions.</param>
/// <param name="notices">The page's notices, to say why a page at work isn't left.</param>
public sealed class SettingsSections(IReadOnlyList<SettingsPage> pages, IServiceProvider services, Confirmations confirmations, Notices notices)
    : ISettingsDialog, IOpenForms
{
    private readonly List<Follower> _followers = [];

    /// <summary>Whether the closing under way was a move to another address.</summary>
    private bool _movedOn;

    /// <summary>Set while the question about unsaved changes is up, so a second one arriving meanwhile is turned away.</summary>
    private bool _isAsking;

    /// <summary>Raised when the dialog opens, closes or shows another page.</summary>
    public event Action? Changed;

    /// <summary>What's listed now: each group with a page for whoever is signed in, in the order the app first lists one of it.</summary>
    public IReadOnlyList<SettingsEntry> Entries =>
        [.. pages.Where(page => page.IsListed(services)).GroupBy(page => page.Group).Select(group => new SettingsEntry(group.Key, [.. group]))];

    /// <summary>The pages listed now, entry by entry.</summary>
    public IReadOnlyList<SettingsPage> Pages => [.. Entries.SelectMany(entry => entry.Pages)];

    /// <summary>The page the dialog shows; null while it's closed.</summary>
    public SettingsPage? Showing { get; private set; }

    public bool IsOpen => Showing is not null;

    /// <summary>What's typed on the page showing until its Save; null when it has none.</summary>
    public ISettingsForm? Form { get; private set; }

    /// <summary>Opens the dialog on the first page; open already, it stays as it is.</summary>
    public void Open()
    {
        if (Showing is null)
        {
            Show(Pages[0]);
        }
    }

    /// <summary>
    /// Whether a page is at work (a backup, a restore: <see cref="IBusyWork"/>). It isn't left then, as what it asks next needs its
    /// page there to answer.
    /// </summary>
    public bool IsAtWork => services.GetServices<IBusyWork>().Any(work => work.KeepsWindowOpen is not null);

    /// <summary>Says why a page at work isn't left.</summary>
    public void SayAtWork() => notices.ShowError("Settings is busy. Wait for it to finish.");

    /// <summary>Opens the dialog on <paramref name="page"/>, or shows it when it's open, once the page showing may be left.</summary>
    public async Task OpenAsync(SettingsPage page)
    {
        if (Showing is not null && Showing != page && IsAtWork)
        {
            SayAtWork();
            return;
        }

        if (Showing != page && await MayLeaveAsync())
        {
            Show(page);
        }
    }

    /// <summary>Shows the page after the one showing (1) or the one before (-1), through every entry's tabs, round from the last to the first.</summary>
    public Task StepAsync(int delta)
    {
        var listed = Pages;
        var at = listed.TakeWhile(page => page != Showing).Count();
        return Showing is null || at == listed.Count ? Task.CompletedTask : OpenAsync(listed[(at + delta + listed.Count) % listed.Count]);
    }

    /// <summary>
    /// Whether the page showing may be left: it has no unsaved changes, or the user, asked, had them saved or put back.
    /// </summary>
    public async Task<bool> MayLeaveAsync()
    {
        if (Form is not { HasUnsavedChanges: true } form || Showing is not { } page)
        {
            return true;
        }

        if (_isAsking)
        {
            return false;
        }

        _isAsking = true;
        UnsavedChangesAnswer answer;
        try
        {
            answer = await confirmations.AskAboutUnsavedChangesAsync(ScreenState.UnsavedChangesQuestion(page.Name));
        }
        finally
        {
            _isAsking = false;
        }

        switch (answer)
        {
            case UnsavedChangesAnswer.Save:
                // Refused, or not confirmed (a row deleted): the page says why, and stays.
                await form.SaveCommand.ExecuteAsync();
                return !form.HasUnsavedChanges;
            case UnsavedChangesAnswer.DontSave:
                await form.DiscardCommand.ExecuteAsync();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Closes the dialog, asking nothing: whoever closes it has (<see cref="MayLeaveAsync"/>). With
    /// <paramref name="movedOn"/>, for a move to another address.
    /// </summary>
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

    /// <summary>The page showing has <paramref name="form"/> to save, until what's returned is disposed: its SettingsSaveBar's.</summary>
    public IDisposable Hold(ISettingsForm form)
    {
        Form = form;
        return new Held(this, form);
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

    /// <summary>Tells the screens the dialog has closed: SettingsDialog's, once it's drawn closed and its page has gone.</summary>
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

    // The window asks about the page's changes as it closes, as it does about the record views' (UnsavedChangesGuard).
    IReadOnlyList<IUnsavedChangesScreen> IOpenForms.OpenForms => Form is { } form ? [new FormShowing(this, form)] : [];

    private void Show(SettingsPage page)
    {
        Showing = page;
        Changed?.Invoke();
    }

    private sealed class FormShowing(SettingsSections sections, ISettingsForm form) : IUnsavedChangesScreen
    {
        public bool HasUnsavedChanges => form.HasUnsavedChanges;

        public Task<bool> ResolveUnsavedChangesAsync(bool revert) => sections.MayLeaveAsync();
    }

    // The page that comes has its own by the time the one that goes lets go.
    private sealed class Held(SettingsSections sections, ISettingsForm form) : IDisposable
    {
        public void Dispose()
        {
            if (sections.Form == form)
            {
                sections.Form = null;
            }
        }
    }

    private sealed class Follower(SettingsSections sections, Func<Task> load, bool cameWhileOpen) : IDisposable
    {
        public Func<Task> Load => load;

        /// <summary>Whether it's a screen first shown while the dialog was open.</summary>
        public bool CameWhileOpen { get; set; } = cameWhileOpen;

        public void Dispose() => sections._followers.Remove(this);
    }
}
