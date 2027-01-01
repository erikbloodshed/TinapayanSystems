using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Presentation.App;
using TinapayanRMS.Presentation.PriceSimulator;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.Presentation.Reports;
using TinapayanRMS.Presentation.SubRecipes;

namespace TinapayanRMS.Components.Layout;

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
            [MenuEntry.Setting(SettingsPages.Backups, AppIcon.Save), MenuEntry.Setting(SettingsPages.Databases, AppIcon.Stock)],
            [MenuEntry.Setting(SettingsPages.StartOver, AppIcon.Reset)],
        ]),
        new("Materials", AppIcon.RawMaterials,
        [
            [
                MenuEntry.New("New Raw Material", "raw-materials", s => s.GetRequiredService<RawMaterialsState>().NewCommand.ExecuteAsync()),
                MenuEntry.Screen("Raw Material List", AppIcon.RawMaterials, "raw-materials") with { OnHome = true, TabName = "Raw Materials" },
            ],
            [
                MenuEntry.Setting(SettingsPages.MaterialCategories, AppIcon.Folder),
                MenuEntry.Setting(SettingsPages.UnitsOfMeasure, AppIcon.UnitsOfMeasure),
            ],
        ]),
        new("Recipes", AppIcon.ProductList,
        [
            [
                MenuEntry.New("New Product", "products", s => s.GetRequiredService<ProductsState>().NewCommand.ExecuteAsync()) with { OnHome = true },
                MenuEntry.New("New Composite Product", "products", s => s.GetRequiredService<ProductsState>().NewCompositeCommand.ExecuteAsync()),
                MenuEntry.Screen("Product List", AppIcon.ProductList, "products") with { OnHome = true, TabName = "Products" },
            ],
            [
                MenuEntry.New("New Sub-Recipe", "sub-recipes", s => s.GetRequiredService<SubRecipesState>().NewCommand.ExecuteAsync()),
                MenuEntry.Screen("Sub-Recipe List", AppIcon.SubRecipes, "sub-recipes") with { OnHome = true, TabName = "Sub-Recipes" },
            ],
            [
                MenuEntry.Setting(SettingsPages.ProductCategories, AppIcon.Folder),
                MenuEntry.Setting(SettingsPages.ProductTags, AppIcon.Groups),
                MenuEntry.Setting(SettingsPages.RecipeRoles, AppIcon.Section),
            ],
        ]),
        new("Pricing", AppIcon.PriceSimulator,
        [
            [
                MenuEntry.Screen(PriceSimulatorState.ExportTitle, AppIcon.PriceSimulator, "price-simulator") with { OnHome = true },
                MenuEntry.Setting(SettingsPages.Costing, AppIcon.Calculate),
            ],
        ]),
        new("Reports", AppIcon.Reports,
        [
            [.. ReportsState.Reports.Select(report => MenuEntry.Screen(report.Title, AppIcon.Reports, $"reports/{report.Name}"))],
        ]),
        new("Settings", AppIcon.Settings,
        [
            [
                MenuEntry.Setting(SettingsPages.Company, AppIcon.Company),
                MenuEntry.Setting(SettingsPages.Printing, AppIcon.Print),
                MenuEntry.Setting(SettingsPages.Mms, AppIcon.Link),
                MenuEntry.Setting(SettingsPages.PasswordAndLock, AppIcon.Lock),
            ],
            [new MenuEntry("All Settings", AppIcon.Settings)],
            [MenuEntry.Setting(SettingsPages.About, AppIcon.About)],
        ]),
    ];

    /// <summary>The app's screens, as Find lists them.</summary>
    public static IReadOnlyList<QuickFindResult> FoundScreens(this AppMenu menu) =>
    [
        .. menu.Entries.Where(entry => entry.IsScreen)
            .Select(entry => new QuickFindResult(entry.Address!, entry.Label, "Screen", menu.ModuleOf(entry).Label) { OtherName = entry.TabName }),
    ];
}
