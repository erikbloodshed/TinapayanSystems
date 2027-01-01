using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>The app's Menu (MenuModules): its modules, what its own entries do, and who sees which. Shared's MainMenuTests have the rest.</summary>
public class MainMenuTests
{
    private static string[] Modules(IRenderedComponent<MainMenu> menu) => [.. menu.FindAll(".main-menu-module").Select(m => m.TextContent.Trim())];

    private static string[] Entries(IRenderedComponent<MainMenu> menu) => [.. menu.FindAll(".main-menu-entry").Select(e => e.TextContent.Trim())];

    private static string Showing(IRenderedComponent<MainMenu> menu) => menu.Find(".main-menu-module.active").TextContent.Trim();

    private static async Task<IRenderedComponent<MainMenu>> OpenAsync(BunitContext context, string address = "items")
    {
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        var menu = context.Render<MainMenu>();
        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        return menu;
    }

    private static async Task ShowAsync(IRenderedComponent<MainMenu> menu, string module)
    {
        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == module).ClickAsync(new MouseEventArgs());
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be(module));
    }

    private static Task ChooseAsync(IRenderedComponent<MainMenu> menu, string entry) =>
        menu.FindAll(".main-menu-entry").Single(e => e.TextContent.Trim() == entry).ClickAsync(new MouseEventArgs());

    [Test]
    [Arguments("purchase-orders/42", "Purchasing", "Purchase Order List")]
    [Arguments("stock-control/counts", "Inventory", "Count Sheets")]
    [Arguments("reports/stock-card", "Reports", "Stock Card")]
    public async Task It_opens_on_the_module_of_the_screen_showing_whose_entry_is_marked(string address, string module, string entry)
    {
        await using var context = AppServices.NewContext();

        var menu = await OpenAsync(context, address);

        Modules(menu).Should().Equal("General", "Purchasing", "Inventory", "Reports", "Settings");
        Showing(menu).Should().Be(module);
        menu.FindAll(".main-menu-entry[aria-current='page']").Select(e => e.TextContent.Trim()).Should().Equal(entry);
    }

    [Test]
    public async Task New_starts_a_record_in_its_screen()
    {
        await using var context = AppServices.NewContext();
        var orders = context.Services.GetRequiredService<PurchaseOrdersState>();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Purchasing");

        await ChooseAsync(menu, "New Purchase Order");

        orders.Form!.TabTitle.Should().Be("New order");
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/purchase-orders");
    }

    [Test]
    public async Task New_Supplier_asks_about_the_one_being_typed_first()
    {
        await using var context = AppServices.NewContext();
        var suppliers = context.Services.GetRequiredService<SuppliersState>();
        var questions = context.Services.GetRequiredService<Confirmations>();
        suppliers.Name = "Mills Co";
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Purchasing");

        var choosing = ChooseAsync(menu, "New Supplier");
        await menu.WaitForAssertionAsync(() => questions.Question.Should().Be("Save changes to Mills Co?"));
        questions.Answer(UnsavedChangesAnswer.Cancel);
        await choosing;
        suppliers.Name.Should().Be("Mills Co");

        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        await ShowAsync(menu, "Purchasing");
        choosing = ChooseAsync(menu, "New Supplier");
        await menu.WaitForAssertionAsync(() => questions.Question.Should().NotBeNull());
        questions.Answer(UnsavedChangesAnswer.DontSave);
        await choosing;
        suppliers.Name.Should().BeEmpty();
    }

    [Test]
    public async Task A_filter_is_put_on_its_list_and_the_list_itself_takes_it_off()
    {
        await using var context = AppServices.NewContext();
        var orders = context.Services.GetRequiredService<PurchaseOrdersState>();
        var menu = await OpenAsync(context, "purchase-orders/42");

        await ChooseAsync(menu, "Unreceived");
        orders.List.Filter.Should().Be(orders.Unreceived);
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/purchase-orders/42", "the screen shows already");

        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        await ChooseAsync(menu, "Purchase Order List");
        orders.List.Filter.Should().BeNull();
    }

    [Test]
    public void Each_report_and_screen_is_listed_as_itself_once()
    {
        var screens = MenuModules.All.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen).Select(e => e.Address).ToList();

        screens.Should().OnlyHaveUniqueItems("a tab is named after the one entry that is its screen");
        screens.Should().Contain(["reports/stock-on-hand", "reports/stock-card", "reports/consumption", "reports/low-stock", "reports/purchase-order-status"]);
    }

    [Test]
    public async Task Find_has_each_screen_by_the_Menus_name_and_its_tabs()
    {
        await using var context = AppServices.NewContext();
        var found = context.Services.GetRequiredService<AppMenu>().FoundScreens(context.Services);

        foreach (var screen in MenuModules.All.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen))
        {
            QuickFindState.Match(found, screen.Label).Select(r => r.Address).Should().Contain(screen.Address);
            QuickFindState.Match(found, screen.TabName)[0].Address.Should().Be(screen.Address, "it is what its tab reads");
        }
    }

    [Test]
    public async Task A_user_sees_only_what_their_rights_let_them_and_no_module_with_nothing_in_it()
    {
        await using var context = AppServices.NewContext().SignedInAs(new SignedInUser(
            2, "line", "Line Lead", false, [new(AccessArea.MaterialTransfers, true, true), new(AccessArea.Items, true, false)]));

        var menu = await OpenAsync(context);

        Modules(menu).Should().Equal("General", "Inventory", "Settings");
        Entries(menu).Should().Equal(["Item List", "Categories", "Material Transfers"], "New takes the right to change items");

        await ShowAsync(menu, "Settings");
        Entries(menu).Should().Equal("Company", "Stock and Purchasing", "Printing", "My Account", "All Settings", "About");
    }
}
