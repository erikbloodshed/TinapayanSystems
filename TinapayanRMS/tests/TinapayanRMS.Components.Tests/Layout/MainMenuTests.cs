using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Components.Workspace;
using TinapayanRMS.Components.Layout;
using TinapayanRMS.Components.Pages;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.App;
using TinapayanRMS.Presentation.Products;

namespace TinapayanRMS.Components.Tests.Layout;

/// <summary>The app's Menu (MenuModules): its modules and what its own entries do. Shared's MainMenuTests have the rest.</summary>
public class MainMenuTests
{
    private static string[] Modules(IRenderedComponent<MainMenu> menu) => [.. menu.FindAll(".main-menu-module").Select(m => m.TextContent.Trim())];

    private static string Showing(IRenderedComponent<MainMenu> menu) => menu.Find(".main-menu-module.active").TextContent.Trim();

    private static NavigationManager Navigation(BunitContext context) => context.Services.GetRequiredService<NavigationManager>();

    private static async Task<IRenderedComponent<MainMenu>> OpenAsync(BunitContext context, string address)
    {
        Navigation(context).NavigateTo(address);
        var menu = context.Render<MainMenu>();
        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        return menu;
    }

    private static Task ChooseAsync(IRenderedComponent<MainMenu> menu, string entry) =>
        menu.FindAll(".main-menu-entry").Single(e => e.TextContent.Trim() == entry).ClickAsync(new MouseEventArgs());

    [Test]
    [Arguments("products/42", "Recipes", "Product List")]
    [Arguments("raw-materials", "Materials", "Raw Material List")]
    [Arguments("price-simulator", "Pricing", "Price Simulator")]
    [Arguments("reports/margin-erosion", "Reports", "Margin Erosion")]
    public async Task It_opens_on_the_module_of_the_screen_showing_whose_entry_is_marked(string address, string module, string entry)
    {
        await using var context = AppServices.NewContext();

        var menu = await OpenAsync(context, address);

        Modules(menu).Should().Equal("General", "Materials", "Recipes", "Pricing", "Reports", "Settings");
        Showing(menu).Should().Be(module);
        menu.FindAll(".main-menu-entry[aria-current='page']").Select(e => e.TextContent.Trim()).Should().Equal(entry);
    }

    [Test]
    [Arguments("New Product", false)]
    [Arguments("New Composite Product", true)]
    public async Task New_starts_a_product_in_its_screen(string entry, bool isComposite)
    {
        await using var context = AppServices.NewContext();
        var products = context.Services.GetRequiredService<ProductsState>();
        var menu = await OpenAsync(context, "sub-recipes");

        await ChooseAsync(menu, entry);

        Navigation(context).Uri.Should().EndWith("/products");
        (products.Form!.IsEditingComposite, products.List.TreeNameEdit is null).Should().Be((isComposite, false), "its name is typed in the list");
    }

    [Test]
    public async Task A_page_of_Settings_opens_over_the_screen_showing()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "raw-materials/7");

        await ChooseAsync(menu, "Material Categories");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.MaterialCategories);
        Navigation(context).Uri.Should().EndWith("/raw-materials/7");
    }

    [Test]
    public void Each_screen_is_listed_as_itself_once()
    {
        MenuModules.All.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen).Select(e => e.Address).Should().BeEquivalentTo(
            ["home", "raw-materials", "products", "sub-recipes", "price-simulator", "reports/product-costs", "reports/raw-material-prices", "reports/cost-buffers",
                "reports/cost-drivers", "reports/margin-erosion"],
            "a tab is named after the one entry that is its screen");
    }

    [Test]
    public async Task Find_has_each_screen_by_the_Menus_name_and_its_tabs()
    {
        await using var context = AppServices.NewContext();
        var found = context.Services.GetRequiredService<AppMenu>().FoundScreens();

        foreach (var screen in MenuModules.All.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen))
        {
            QuickFindState.Match(found, screen.Label).Select(r => r.Address).Should().Contain(screen.Address);
            QuickFindState.Match(found, screen.TabName)[0].Address.Should().Be(screen.Address, "it is what its tab reads");
        }
    }

    [Test]
    public async Task The_app_opens_on_Home_with_a_shortcut_to_whats_used_most()
    {
        await using var context = AppServices.NewContext();
        context.Render<Start>();
        Navigation(context).Uri.Should().EndWith("/home");

        var home = context.Render<Home>();

        home.FindAll(".home-shortcut").Select(card => card.TextContent.Trim()).Should().Equal(
            "Raw Material List", "New Product", "Product List", "Sub-Recipe List", "Price Simulator");
    }
}
