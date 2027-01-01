using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Workspace;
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
/// The Menu's modules, which the shared AppMenu is made of: the one list the Menu, Home's shortcuts and Find's
/// screens are read from, and the window's tabs named from. A new screen is a line here, in the module its work belongs to.
/// </summary>
public static class MenuModules
{
    public static IReadOnlyList<MenuModule> All { get; } =
    [
        new("General", AppIcon.Home,
        [
            [MenuEntry.Home],
            [MenuEntry.Setting(SettingsPages.ImportAndExport, AppIcon.Upload)],
            [MenuEntry.Setting(SettingsPages.Backups, AppIcon.Save), MenuEntry.Setting(SettingsPages.MasterReset, AppIcon.Reset)],
        ]),
        new("Purchasing", AppIcon.PurchaseOrders,
        [
            [
                MenuEntry.New("New Purchase Order", "purchase-orders", s => s.GetRequiredService<PurchaseOrdersState>().NewCommand.ExecuteAsync()).For(AccessArea.PurchaseOrders) with { OnHome = true },
                MenuEntry.Screen("Purchase Order List", AppIcon.PurchaseOrders, "purchase-orders", s => FilterOrders(s, _ => null)).For(AccessArea.PurchaseOrders) with { OnHome = true, TabName = "Purchase Orders" },
                MenuEntry.Filter("Unreceived", AppIcon.Receiving, "purchase-orders", s => FilterOrders(s, orders => orders.Unreceived)).For(AccessArea.PurchaseOrders),
                MenuEntry.Filter("Recent", AppIcon.Restore, "purchase-orders", s => FilterOrders(s, orders => orders.Recent)).For(AccessArea.PurchaseOrders),
            ],
            [
                MenuEntry.New("New Supplier", "suppliers", NewSupplierAsync).For(AccessArea.Suppliers),
                MenuEntry.Screen("Supplier List", AppIcon.Suppliers, "suppliers").For(AccessArea.Suppliers) with { TabName = "Suppliers" },
            ],
            [MenuEntry.Screen("Reorder Stock", AppIcon.Calculate, "reorder-stock").For(AccessArea.PurchaseOrders) with { OnHome = true }],
        ]),
        new("Inventory", AppIcon.Items,
        [
            [
                MenuEntry.New("New Item", "items", s => s.GetRequiredService<ItemsState>().NewCommand.ExecuteAsync()).For(AccessArea.Items),
                MenuEntry.Screen("Item List", AppIcon.Items, "items").For(AccessArea.Items) with { OnHome = true, TabName = "Items" },
                MenuEntry.Setting(SettingsPages.Categories, AppIcon.Folder),
            ],
            [
                MenuEntry.AlsoHere(ReportsState.StockOnHandTitle, AppIcon.Stock, "reports/stock-on-hand").For(AccessArea.Reports) with { OnHome = true },
                MenuEntry.AlsoHere(ReportsState.StockCardTitle, AppIcon.StockControl, "reports/stock-card").For(AccessArea.Reports),
            ],
            [
                MenuEntry.Screen("Material Transfers", AppIcon.Requisitions, "material-transfers").For(AccessArea.MaterialTransfers) with { OnHome = true },
                MenuEntry.Screen("Returns", AppIcon.Returns, "returns").For(AccessArea.Returns) with { OnHome = true },
            ],
            [
                MenuEntry.Screen("Wastage", AppIcon.Warning, "stock-control/wastage").For(AccessArea.StockControl),
                MenuEntry.Screen("Adjustments", AppIcon.Edit, "stock-control/adjustments").For(AccessArea.StockControl),
                MenuEntry.Screen("Count Sheets", AppIcon.Calculate, "stock-control/counts").For(AccessArea.StockControl) with { OnHome = true },
                MenuEntry.Screen("Transfers", AppIcon.Move, "stock-control/transfers").For(AccessArea.StockControl),
            ],
        ]),
        new("Reports", AppIcon.Reports,
        [
            [.. ReportsState.Reports.Select(report => MenuEntry.Screen(report.Title, AppIcon.Reports, $"reports/{report.Name}").For(AccessArea.Reports))],
        ]),
        new("Settings", AppIcon.Settings,
        [
            [
                MenuEntry.Setting(SettingsPages.Company, AppIcon.Company),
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

    /// <summary>The entry for whoever may see <paramref name="area"/>, or, for New, may change what's in it.</summary>
    private static MenuEntry For(this MenuEntry entry, AccessArea area) => entry with
    {
        IsAllowed = entry.IsNew
            ? services => services.GetRequiredService<CurrentUserState>().CanEdit(area)
            : services => services.GetRequiredService<CurrentUserState>().CanView(area),
    };

    /// <summary>The screens whoever is signed in may see, as Find lists them.</summary>
    public static IReadOnlyList<FoundRecord> FoundScreens(this AppMenu menu, IServiceProvider services) =>
    [
        .. menu.Entries.Where(entry => entry.IsScreen && entry.IsAllowed(services))
            .Select(entry => new FoundRecord(entry.Address!, entry.Label, "Screen", menu.ModuleOf(entry).Label) { OtherName = entry.TabName }),
    ];
}
