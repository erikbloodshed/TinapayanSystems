using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;

namespace TinapayanMMS.Components.Layout;

/// <summary>
/// An entry of the Menu: a screen at its <see cref="Address"/>, or a page of Settings; with neither, Settings itself.
/// </summary>
/// <param name="Label">Its name, a word or a few.</param>
/// <param name="Icon">Its icon, before the name.</param>
public sealed record MenuEntry(string Label, AppIcon Icon)
{
    public string? Address { get; private init; }

    public SettingsPage? Page { get; private init; }

    /// <summary>The right to see it takes, for a screen.</summary>
    private AccessArea? Area { get; init; }

    /// <summary>A screen, for whoever may see <paramref name="area"/>.</summary>
    public static MenuEntry Screen(string label, AppIcon icon, string address, AccessArea area) => new(label, icon) { Address = address, Area = area };

    /// <summary>A page of Settings, by its own name, for whoever Settings lists it for.</summary>
    public static MenuEntry Setting(SettingsPage page, AppIcon icon) => new(page.Name, icon) { Page = page };

    /// <summary>Whether whoever is signed in has it in their Menu.</summary>
    public bool IsListed(IServiceProvider services) =>
        Area is { } area ? services.GetRequiredService<CurrentUserState>().CanView(area) : Page?.IsListed(services) ?? true;

    /// <summary>Whether <paramref name="path"/> is the entry's address, or under it (a record's).</summary>
    public bool IsAt(string path) =>
        Address is { } address
        && (string.Equals(path, address, StringComparison.OrdinalIgnoreCase) || path.StartsWith(address + "/", StringComparison.OrdinalIgnoreCase));
}

/// <summary>A module of the Menu: what the shop calls a part of the work, with its entries in groups, a line between two.</summary>
/// <param name="Label">Its name.</param>
/// <param name="Icon">Its icon.</param>
/// <param name="Tint">The class with its colour (app.css), which it and its entries share.</param>
/// <param name="Groups">Its entries.</param>
public sealed record MenuModule(string Label, AppIcon Icon, string Tint, IReadOnlyList<IReadOnlyList<MenuEntry>> Groups);

/// <summary>
/// What the app can do, by module, as inFlow's menu has it: the one list the Menu is drawn from, and the window's tabs are named
/// from. A new screen is a line here,
/// in the module its work belongs to.
/// </summary>
public static class AppMenu
{
    public static IReadOnlyList<MenuModule> Modules { get; } =
    [
        new("General", AppIcon.Home, "tint-general",
        [
            [MenuEntry.Setting(SettingsPages.ImportAndExport, AppIcon.Upload)],
            [MenuEntry.Setting(SettingsPages.Backups, AppIcon.Save), MenuEntry.Setting(SettingsPages.MasterReset, AppIcon.Reset)],
        ]),
        new("Purchasing", AppIcon.PurchaseOrders, "tint-purchasing",
        [
            [MenuEntry.Screen("Purchase Orders", AppIcon.PurchaseOrders, "purchase-orders", AccessArea.PurchaseOrders)],
            [MenuEntry.Screen("Suppliers", AppIcon.Suppliers, "suppliers", AccessArea.Suppliers)],
            [MenuEntry.Screen("Reorder Stock", AppIcon.Calculate, "reorder-stock", AccessArea.PurchaseOrders)],
        ]),
        new("Inventory", AppIcon.Items, "tint-inventory",
        [
            [
                MenuEntry.Screen("Items", AppIcon.Items, "items", AccessArea.Items),
                MenuEntry.Setting(SettingsPages.Categories, AppIcon.Folder),
            ],
            [
                MenuEntry.Screen("Material Transfers", AppIcon.Requisitions, "material-transfers", AccessArea.MaterialTransfers),
                MenuEntry.Screen("Returns", AppIcon.Returns, "returns", AccessArea.Returns),
            ],
            [
                MenuEntry.Screen("Wastage", AppIcon.Warning, "stock-control/wastage", AccessArea.StockControl),
                MenuEntry.Screen("Adjustments", AppIcon.Edit, "stock-control/adjustments", AccessArea.StockControl),
                MenuEntry.Screen("Count Sheets", AppIcon.Calculate, "stock-control/counts", AccessArea.StockControl),
                MenuEntry.Screen("Transfers", AppIcon.Move, "stock-control/transfers", AccessArea.StockControl),
            ],
        ]),
        new("Reports", AppIcon.Reports, "tint-reports",
        [
            [MenuEntry.Screen("All Reports", AppIcon.Reports, "reports", AccessArea.Reports)],
        ]),
        new("Settings", AppIcon.Settings, "tint-settings",
        [
            [
                MenuEntry.Setting(SettingsPages.StockAndPurchasing, AppIcon.StockControl),
                MenuEntry.Setting(SettingsPages.Printing, AppIcon.Print),
                MenuEntry.Setting(SettingsPages.MyAccount, AppIcon.Account),
                MenuEntry.Setting(SettingsPages.ConnectedApps, AppIcon.Link),
            ],
            [new MenuEntry("All Settings", AppIcon.Settings)],
            [MenuEntry.Setting(SettingsPages.About, AppIcon.About)],
        ]),
    ];

    /// <summary>The screen at <paramref name="path"/>, or whose record is; null for none of the Menu's.</summary>
    public static MenuEntry? ScreenAt(string path) =>
        Modules.SelectMany(module => module.Groups).SelectMany(group => group).FirstOrDefault(entry => entry.IsAt(path));

    /// <summary>The module <paramref name="entry"/> is in.</summary>
    public static MenuModule ModuleOf(MenuEntry entry) => Modules.First(module => module.Groups.Any(group => group.Contains(entry)));

    /// <summary>The address showing, from the app's root and with nothing after it: "items/42".</summary>
    public static string ScreenPath(this NavigationManager navigation) =>
        navigation.ToBaseRelativePath(navigation.Uri).Split('?', '#')[0].Trim('/');
}
