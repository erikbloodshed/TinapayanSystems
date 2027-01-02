using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Settings;

/// <summary>
/// An entry of Settings' list: pages about one subject, each a tab of it (docs/adr/0024-settings-entries-with-tabs.md). One with a
/// single page listed has that page's name, and no tabs. An app adds its own to those the apps share.
/// </summary>
/// <param name="Name">What the list calls it.</param>
/// <param name="Icon">What the list draws before its name.</param>
public sealed record SettingsGroup(string Name, AppIcon Icon)
{
    /// <summary>Who the business is, and what its printouts say.</summary>
    public static SettingsGroup Company { get; } = new("Company", AppIcon.Company);

    /// <summary>The lists the screens pick from.</summary>
    public static SettingsGroup Lists { get; } = new("Lists", AppIcon.Section);

    /// <summary>What's one person's own, in an app everyone signs in to.</summary>
    public static SettingsGroup Personal { get; } = new("Personal", AppIcon.Account);

    /// <summary>What's one person's own, where that's only the keys.</summary>
    public static SettingsGroup Keyboard { get; } = new("Keyboard", AppIcon.Keyboard);

    /// <summary>The business's other apps.</summary>
    public static SettingsGroup Connections { get; } = new("Connections", AppIcon.Link);

    /// <summary>Who gets in, in an app with one password.</summary>
    public static SettingsGroup PasswordAndLock { get; } = new("Password and Lock", AppIcon.Lock);

    /// <summary>The data: its safety, which of it is open, and clearing it.</summary>
    public static SettingsGroup Data { get; } = new("Data", AppIcon.Data);

    /// <summary>The app itself.</summary>
    public static SettingsGroup About { get; } = new("About", AppIcon.About);
}

/// <summary>A group with the pages of it listed now, one or more: what Settings' list has an entry for.</summary>
public sealed record SettingsEntry(SettingsGroup Group, IReadOnlyList<SettingsPage> Pages)
{
    /// <summary>The group's name, or its page's where it's the only one.</summary>
    public string Name => HasTabs ? Group.Name : Pages[0].Name;

    /// <summary>Whether its pages are tabs: it has more than one.</summary>
    public bool HasTabs => Pages.Count > 1;
}

/// <summary>Who a page's settings are for, as its heading says where that isn't everyone.</summary>
public enum SettingsReach
{
    /// <summary>Kept with the data: every PC.</summary>
    Everyone,

    /// <summary>Kept for the person signed in, on every PC.</summary>
    You,

    /// <summary>Kept for the Windows user, on this PC.</summary>
    YouOnThisPc,

    /// <summary>About the PC the app is on.</summary>
    ThisPc,
}

/// <summary>
/// A page of an app's Settings: where the list has it, and what its heading says. The app lists its own
/// (<see cref="SettingsSections"/>).
/// </summary>
/// <param name="Name">Its name, in the Menu, a search and what it asks; and its entry's and its tab's, unless they have their own.</param>
/// <param name="Group">The entry it's in.</param>
/// <param name="Component">The component that draws it, under its heading.</param>
/// <param name="Summary">What it's for, in a sentence: Search finds the page by it. It isn't shown.</param>
/// <param name="Reach">Who it's for.</param>
public sealed record SettingsPage(string Name, SettingsGroup Group, Type Component, string Summary, SettingsReach Reach)
{
    /// <summary>What its tab says; its name, unless the entry has that name already.</summary>
    public string TabName { get; init; } = Name;

    /// <summary>What's on it, by the names the page gives them: Search finds the page by these as well as by its name.</summary>
    public IReadOnlyList<string> Holds { get; init; } = [];

    /// <summary>Whether it's there to clear the app's data, so it shows in red.</summary>
    public bool ClearsData { get; init; }

    /// <summary>Whether it's listed now, for whoever is signed in; always, unless the app says.</summary>
    public Func<IServiceProvider, bool> IsListed { get; init; } = static _ => true;

    /// <summary>
    /// What <paramref name="query"/> finds here: null when it finds nothing, the page's own name (or its tab's, its entry's or its summary) as an
    /// empty text, or the name of what's on it. Every word typed has to be there, in any case and any order.
    /// </summary>
    public string? Find(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Has(string text) => words.All(word => text.Contains(word, StringComparison.CurrentCultureIgnoreCase));
        if (Has(Name))
        {
            return string.Empty;
        }

        return Holds.FirstOrDefault(Has) ?? (Has($"{Name} {TabName} {Group.Name} {Summary} {string.Join(' ', Holds)}") ? string.Empty : null);
    }
}
