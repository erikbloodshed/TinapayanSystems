using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Reports;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.UseCases.QuickFind;

namespace TinapayanMMS.Components.Layout;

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

    /// <summary>Whether it's the screen itself, whose name its tab has, not a way into one the Menu lists elsewhere.</summary>
    public bool IsScreen { get; private init; }

    /// <summary>Whether it's a filter of the list above it, set in under it.</summary>
    public bool IsFilter { get; private init; }

    /// <summary>Whether Home has a shortcut to it.</summary>
    public bool OnHome { get; init; }

    /// <summary>The right it takes, for a screen: to see it, or for New to change what's in it.</summary>
    private AccessArea? Area { get; init; }

    /// <summary>Whether it starts a new record in its screen, which takes the right to change what's in it.</summary>
    public bool IsNew { get; private init; }

    /// <summary>The first screen, for everyone.</summary>
    public static MenuEntry Home { get; } = new("Home", AppIcon.Home) { Address = "home", IsScreen = true };

    /// <summary>A screen, for whoever may see <paramref name="area"/>.</summary>
    public static MenuEntry Screen(string label, AppIcon icon, string address, AccessArea area, Func<IServiceProvider, Task>? start = null) =>
        new(label, icon) { Address = address, Area = area, Start = start, IsScreen = true };

    /// <summary>A screen the Menu lists in another module, here as well.</summary>
    public static MenuEntry AlsoHere(string label, AppIcon icon, string address, AccessArea area) => new(label, icon) { Address = address, Area = area };

    /// <summary>A new record in the screen at <paramref name="address"/>, for whoever may change what's in it.</summary>
    public static MenuEntry New(string label, string address, AccessArea area, Func<IServiceProvider, Task> start) =>
        new(label, AppIcon.Add) { Address = address, Area = area, IsNew = true, Start = start };

    /// <summary>The list above it with only some of its records.</summary>
    public static MenuEntry Filter(string label, AppIcon icon, string address, AccessArea area, Func<IServiceProvider, Task> start) =>
        new(label, icon) { Address = address, Area = area, Start = start, IsFilter = true };

    /// <summary>A page of Settings, by its own name, for whoever Settings lists it for.</summary>
    public static MenuEntry Setting(SettingsPage page, AppIcon icon) => new(page.Name, icon) { Page = page };

    /// <summary>Whether whoever is signed in has it in their Menu.</summary>
    public bool IsListed(IServiceProvider services) =>
        Area is { } area ? services.GetRequiredService<CurrentUserState>() is var user && (IsNew ? user.CanEdit(area) : user.CanView(area)) : Page?.IsListed(services) ?? true;

    /// <summary>Whether it's the screen at <paramref name="path"/>, or whose record is.</summary>
    public bool IsAt(string path) =>
        IsScreen && Address is { } address
        && (string.Equals(path, address, StringComparison.OrdinalIgnoreCase) || path.StartsWith(address + "/", StringComparison.OrdinalIgnoreCase));
}

/// <summary>A module of the Menu: what the shop calls a part of the work, with its entries in groups, a line between two.</summary>
/// <param name="Label">Its name.</param>
/// <param name="Icon">Its icon.</param>
/// <param name="Tint">The class with its colour (app.css), which it and its entries share.</param>
/// <param name="Groups">Its entries.</param>
public sealed record MenuModule(string Label, AppIcon Icon, string Tint, IReadOnlyList<IReadOnlyList<MenuEntry>> Groups);

/// <summary>
/// What the app can do, by module, as inFlow's menu has it: the one list the Menu, Home's shortcuts and Find's
/// screens are read from, and the window's tabs named from. A new screen is a line here, in the module its work belongs to.
/// </summary>
public static class AppMenu
{
    public static IReadOnlyList<MenuModule> Modules { get; } =
    [
        new("General", AppIcon.Home, "tint-general",
        [
            [MenuEntry.Home],
            [MenuEntry.Setting(SettingsPages.ImportAndExport, AppIcon.Upload)],
            [MenuEntry.Setting(SettingsPages.Backups, AppIcon.Save), MenuEntry.Setting(SettingsPages.MasterReset, AppIcon.Reset)],
        ]),
        new("Purchasing", AppIcon.PurchaseOrders, "tint-purchasing",
        [
            [
                MenuEntry.New("New Purchase Order", "purchase-orders", AccessArea.PurchaseOrders, s => s.GetRequiredService<PurchaseOrdersState>().NewCommand.ExecuteAsync()) with { OnHome = true },
                MenuEntry.Screen("Purchase Order List", AppIcon.PurchaseOrders, "purchase-orders", AccessArea.PurchaseOrders, s => FilterOrders(s, _ => null)) with { OnHome = true },
                MenuEntry.Filter("Unreceived", AppIcon.Receiving, "purchase-orders", AccessArea.PurchaseOrders, s => FilterOrders(s, orders => orders.Unreceived)),
                MenuEntry.Filter("Recent", AppIcon.Restore, "purchase-orders", AccessArea.PurchaseOrders, s => FilterOrders(s, orders => orders.Recent)),
            ],
            [
                MenuEntry.New("New Supplier", "suppliers", AccessArea.Suppliers, NewSupplierAsync),
                MenuEntry.Screen("Supplier List", AppIcon.Suppliers, "suppliers", AccessArea.Suppliers),
            ],
            [MenuEntry.Screen("Reorder Stock", AppIcon.Calculate, "reorder-stock", AccessArea.PurchaseOrders) with { OnHome = true }],
        ]),
        new("Inventory", AppIcon.Items, "tint-inventory",
        [
            [
                MenuEntry.New("New Item", "items", AccessArea.Items, s => s.GetRequiredService<ItemsState>().NewCommand.ExecuteAsync()),
                MenuEntry.Screen("Item List", AppIcon.Items, "items", AccessArea.Items) with { OnHome = true },
                MenuEntry.Setting(SettingsPages.Categories, AppIcon.Folder),
            ],
            [
                MenuEntry.AlsoHere(ReportsState.StockOnHandTitle, AppIcon.Stock, "reports/stock-on-hand", AccessArea.Reports) with { OnHome = true },
                MenuEntry.AlsoHere(ReportsState.StockCardTitle, AppIcon.StockControl, "reports/stock-card", AccessArea.Reports),
            ],
            [
                MenuEntry.Screen("Material Transfers", AppIcon.Requisitions, "material-transfers", AccessArea.MaterialTransfers) with { OnHome = true },
                MenuEntry.Screen("Returns", AppIcon.Returns, "returns", AccessArea.Returns) with { OnHome = true },
            ],
            [
                MenuEntry.Screen("Wastage", AppIcon.Warning, "stock-control/wastage", AccessArea.StockControl),
                MenuEntry.Screen("Adjustments", AppIcon.Edit, "stock-control/adjustments", AccessArea.StockControl),
                MenuEntry.Screen("Count Sheets", AppIcon.Calculate, "stock-control/counts", AccessArea.StockControl) with { OnHome = true },
                MenuEntry.Screen("Transfers", AppIcon.Move, "stock-control/transfers", AccessArea.StockControl),
            ],
        ]),
        new("Reports", AppIcon.Reports, "tint-reports",
        [
            [.. ReportsState.Reports.Select(report => MenuEntry.Screen(report.Title, AppIcon.Reports, $"reports/{report.Name}", AccessArea.Reports))],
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

    private static Task FilterOrders(IServiceProvider services, Func<PurchaseOrdersState, FormsFilter?> filter)
    {
        var orders = services.GetRequiredService<PurchaseOrdersState>();
        orders.List.Filter = filter(orders);
        return Task.CompletedTask;
    }

    // What's typed on its one form is asked about first, by its page or, while that isn't up yet, here.
    private static async Task NewSupplierAsync(IServiceProvider services)
    {
        var suppliers = services.GetRequiredService<SuppliersState>();
        using var answers = services.GetRequiredService<Confirmations>().AnswerFor(suppliers);
        await suppliers.NewCommand.ExecuteAsync();
    }

    /// <summary>The screen at <paramref name="path"/>, or whose record is; null for none of the Menu's.</summary>
    public static MenuEntry? ScreenAt(string path) =>
        Modules.SelectMany(module => module.Groups).SelectMany(group => group).FirstOrDefault(entry => entry.IsAt(path));

    /// <summary>The first screen under <paramref name="path"/>, a bare address no screen is at: "stock-control".</summary>
    public static MenuEntry? ScreenUnder(string path) =>
        Modules.SelectMany(module => module.Groups).SelectMany(group => group)
            .FirstOrDefault(entry => entry.Address?.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>The screens whoever is signed in may see, as Find lists them.</summary>
    public static IReadOnlyList<FoundRecord> FoundScreens(IServiceProvider services) =>
    [
        .. Modules.SelectMany(module => module.Groups.SelectMany(entries => entries)
            .Where(entry => entry.IsScreen && entry.IsListed(services))
            .Select(entry => new FoundRecord(entry.Address!, entry.Label, "Screen", module.Label))),
    ];

    /// <summary>The module <paramref name="entry"/> is in.</summary>
    public static MenuModule ModuleOf(MenuEntry entry) => Modules.First(module => module.Groups.Any(group => group.Contains(entry)));

    /// <summary>The address showing, from the app's root and with nothing after it: "items/42".</summary>
    public static string ScreenPath(this NavigationManager navigation) => navigation.ScreenPath(navigation.Uri);

    /// <summary><paramref name="address"/>, wherever it's from, as <see cref="ScreenPath(NavigationManager)"/> has the one showing; empty for one outside the app.</summary>
    public static string ScreenPath(this NavigationManager navigation, string address)
    {
        var uri = navigation.ToAbsoluteUri(address).ToString();
        return uri.StartsWith(navigation.BaseUri, StringComparison.OrdinalIgnoreCase) ? navigation.ToBaseRelativePath(uri).Split('?', '#')[0].Trim('/') : string.Empty;
    }
}
