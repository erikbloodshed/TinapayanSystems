using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Components.Settings;

namespace TinapayanMMS.Components.Layout;

/// <summary>
/// The Menu (MainMenu, from the title bar's button or F10): whether it's open, on which module, and what whoever is signed in
/// has in it. One per page the window loads.
/// </summary>
public sealed class MainMenuState(NavigationManager navigation, SettingsSections settings, IServiceProvider services)
{
    /// <summary>The entry of the screen the Menu was opened on, if it has one.</summary>
    private MenuEntry? _openedOn;

    /// <summary>Raised when the Menu opens, closes or shows another module.</summary>
    public event Action? Changed;

    /// <summary>The module whose entries show; null while the Menu is closed.</summary>
    public MenuModule? Showing { get; private set; }

    public bool IsOpen => Showing is not null;

    /// <summary>The modules with an entry the user may see.</summary>
    public IReadOnlyList<MenuModule> Modules => [.. AppMenu.Modules.Where(module => GroupsOf(module).Count > 0)];

    /// <summary>The entries of <paramref name="module"/> the user may see, in their groups; a group with none is left out.</summary>
    public IReadOnlyList<IReadOnlyList<MenuEntry>> GroupsOf(MenuModule module) =>
        [.. module.Groups.Select(group => group.Where(entry => entry.IsListed(services)).ToList()).Where(group => group.Count > 0)];

    /// <summary>Whether <paramref name="entry"/> is the screen showing, a record of its own included.</summary>
    public bool IsShowing(MenuEntry entry) => entry.IsAt(navigation.ScreenPath());

    private MenuEntry? ScreenShowing => AppMenu.ScreenAt(navigation.ScreenPath());

    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Opens the Menu on the module of the screen showing, or on the first when none has it.</summary>
    public void Open()
    {
        var modules = Modules;
        _openedOn = ScreenShowing;
        Show(modules.FirstOrDefault(module => GroupsOf(module).Any(group => group.Any(IsShowing))) ?? modules[0]);
    }

    /// <summary>Shows the entries of <paramref name="module"/>.</summary>
    public void Show(MenuModule module)
    {
        if (Showing != module)
        {
            Showing = module;
            Changed?.Invoke();
        }
    }

    public void Close()
    {
        if (IsOpen)
        {
            Showing = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Closes the Menu once another screen shows than the one it was opened on.</summary>
    public void CloseIfScreenChanged()
    {
        if (ScreenShowing != _openedOn)
        {
            Close();
        }
    }

    /// <summary>Closes the Menu and opens <paramref name="entry"/>: its screen, with what it does there, or its page of Settings over the screen showing.</summary>
    public async Task ChooseAsync(MenuEntry entry)
    {
        Close();
        if (entry.Address is { } address)
        {
            // Before anything is left for it: with no room for its tab, the screen showing and what's typed in Settings stay.
            if (!services.GetRequiredService<WorkspaceState>().HasRoomAt(address, entry.IsNew))
            {
                return;
            }

            if (entry.Start is not { } start)
            {
                navigation.NavigateTo(address);
                return;
            }

            // Settings is left before anything starts behind it: a move asks about its changes too, but only once this has gone on.
            if (settings.IsOpen && !await LeaveSettingsAsync())
            {
                return;
            }

            // The screen showing already is left where it is: what it does there moves the address, if anything does.
            if (ScreenShowing?.Address == address)
            {
                settings.Close();
            }
            else
            {
                navigation.NavigateTo(address);
            }

            await start(services);
        }
        else if (entry.Page is { } page)
        {
            await settings.OpenAsync(page);
        }
        else
        {
            settings.Open();
        }
    }

    private async Task<bool> LeaveSettingsAsync()
    {
        if (settings.IsAtWork)
        {
            settings.SayAtWork();
            return false;
        }

        return await settings.MayLeaveAsync();
    }
}
