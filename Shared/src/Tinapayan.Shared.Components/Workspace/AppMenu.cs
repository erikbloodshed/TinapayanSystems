using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Workspace;

/// <summary>
/// An entry of the Menu: a screen at its <see cref="Address"/>, or a page of Settings; with neither, Settings itself. One that does
/// something in a screen (New, a filter of its list) has the screen's address too, and what it does there (<see cref="Start"/>).
/// </summary>
/// <param name="Label">Its name, a word or a few.</param>
/// <param name="Icon">Its icon, before the name.</param>
public sealed record MenuEntry(string Label, AppIcon Icon)
{
    public string? Address { get; private init; }

    public SettingsPage? Page { get; private init; }

    /// <summary>What it does in its screen, on the screen's state; null when it only shows the screen.</summary>
    public Func<IServiceProvider, Task>? Start { get; private init; }

    /// <summary>Whether it's the screen itself, which names its tab, not a way into one the Menu lists elsewhere.</summary>
    public bool IsScreen { get; private init; }

    /// <summary>The name on its tab, whatever the tab shows of it: its label, or the screen's own heading where the label says List.</summary>
    public string TabName { get => field ?? Label; init; }

    /// <summary>Whether it's a filter of the list above it, set in under it.</summary>
    public bool IsFilter { get; private init; }

    /// <summary>Whether Home has a shortcut to it.</summary>
    public bool OnHome { get; init; }

    /// <summary>Whether it starts a new record in its screen.</summary>
    public bool IsNew { get; private init; }

    /// <summary>Whether whoever is signed in may use it; everyone, unless the app says.</summary>
    public Func<IServiceProvider, bool> IsAllowed { get; init; } = static _ => true;

    /// <summary>The first screen, for everyone.</summary>
    public static MenuEntry Home { get; } = new("Home", AppIcon.Home) { Address = "home", IsScreen = true };

    /// <summary>A screen.</summary>
    public static MenuEntry Screen(string label, AppIcon icon, string address, Func<IServiceProvider, Task>? start = null) =>
        new(label, icon) { Address = address, Start = start, IsScreen = true };

    /// <summary>A screen the Menu lists in another module, here as well.</summary>
    public static MenuEntry AlsoHere(string label, AppIcon icon, string address) => new(label, icon) { Address = address };

    /// <summary>A new record in the screen at <paramref name="address"/>.</summary>
    public static MenuEntry New(string label, string address, Func<IServiceProvider, Task> start) =>
        new(label, AppIcon.Add) { Address = address, IsNew = true, Start = start };

    /// <summary>The list above it with only some of its records.</summary>
    public static MenuEntry Filter(string label, AppIcon icon, string address, Func<IServiceProvider, Task> start) =>
        new(label, icon) { Address = address, Start = start, IsFilter = true };

    /// <summary>A page of Settings, by its own name, for whoever Settings lists it for.</summary>
    public static MenuEntry Setting(SettingsPage page, AppIcon icon)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new(page.Name, icon) { Page = page, IsAllowed = page.IsListed };
    }

    /// <summary>Whether it's the screen at <paramref name="path"/>, or whose record is.</summary>
    public bool IsAt(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return IsScreen && Address is { } address
            && (string.Equals(path, address, StringComparison.OrdinalIgnoreCase) || path.StartsWith(address + "/", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>A module of the Menu: what the business calls a part of the work, with its entries in groups, a line between two.</summary>
/// <param name="Label">Its name.</param>
/// <param name="Icon">Its icon.</param>
/// <param name="Groups">Its entries.</param>
public sealed record MenuModule(string Label, AppIcon Icon, IReadOnlyList<IReadOnlyList<MenuEntry>> Groups);

/// <summary>
/// What the app can do, by module, as inFlow's menu has it (docs/adr/0020-one-way-around-the-apps.md): the one list the Menu, Home's
/// shortcuts and Find's screens are read from, and the window's tabs named from. The app lists its own modules (AddWorkspace).
/// </summary>
/// <param name="modules">The app's modules, in the Menu's order. Home is in one of them.</param>
public sealed class AppMenu(IReadOnlyList<MenuModule> modules)
{
    public IReadOnlyList<MenuModule> Modules { get; } = modules;

    /// <summary>Every entry, in the Menu's order.</summary>
    public IReadOnlyList<MenuEntry> Entries { get; } = [.. modules.SelectMany(module => module.Groups).SelectMany(group => group)];

    /// <summary>The screen at <paramref name="path"/>, or whose record is; null for none of the Menu's.</summary>
    public MenuEntry? ScreenAt(string path) => Entries.FirstOrDefault(entry => entry.IsAt(path));

    /// <summary>Home's shortcuts (<see cref="MenuEntry.OnHome"/>), those whoever is signed in may use.</summary>
    public IReadOnlyList<MenuEntry> ShortcutsFor(IServiceProvider services) => [.. Entries.Where(entry => entry.OnHome && entry.IsAllowed(services))];

    /// <summary>The module <paramref name="entry"/> is in.</summary>
    public MenuModule ModuleOf(MenuEntry entry) => Modules.First(module => module.Groups.Any(group => group.Contains(entry)));
}

/// <summary>The address showing, as the Menu and the window's tabs know a screen by it.</summary>
public static class ScreenPaths
{
    /// <summary>The address showing, from the app's root and with nothing after it: "items/42".</summary>
    public static string ScreenPath(this NavigationManager navigation)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        return navigation.ScreenPath(navigation.Uri);
    }

    /// <summary><paramref name="address"/>, wherever it's from, as <see cref="ScreenPath(NavigationManager)"/> has the one showing; empty for one outside the app.</summary>
    public static string ScreenPath(this NavigationManager navigation, string address)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        var uri = navigation.ToAbsoluteUri(address).ToString();
        return uri.StartsWith(navigation.BaseUri, StringComparison.OrdinalIgnoreCase) ? navigation.ToBaseRelativePath(uri).Split('?', '#')[0].Trim('/') : string.Empty;
    }
}
