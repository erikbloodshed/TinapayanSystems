using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Settings;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>MainMenu: the modules, the entries of the one showing, what each opens, and who sees which.</summary>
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
    public async Task Closed_it_draws_nothing()
    {
        await using var context = AppServices.NewContext();

        context.Render<MainMenu>().Markup.Trim().Should().BeEmpty();
    }

    [Test]
    [Arguments("purchase-orders/42", "Purchasing", "Purchase Orders")]
    [Arguments("stock-control/counts", "Inventory", "Count Sheets")]
    [Arguments("reports", "Reports", "All Reports")]
    public async Task It_opens_on_the_module_of_the_screen_showing_whose_entry_is_marked(string address, string module, string entry)
    {
        await using var context = AppServices.NewContext();

        var menu = await OpenAsync(context, address);

        Modules(menu).Should().Equal("General", "Purchasing", "Inventory", "Reports", "Settings");
        Showing(menu).Should().Be(module);
        menu.FindAll(".main-menu-entry[aria-current='page']").Select(e => e.TextContent.Trim()).Should().Equal(entry);
    }

    [Test]
    public async Task An_entry_opens_its_screen_and_closes_the_Menu()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Purchasing");

        await ChooseAsync(menu, "Suppliers");

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/suppliers");
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }

    [Test]
    public async Task A_page_of_Settings_opens_over_the_screen_showing()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "items/42");
        await ShowAsync(menu, "Settings");

        await ChooseAsync(menu, "Printing");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Printing);
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/items/42");
    }

    [Test]
    public async Task All_Settings_opens_Settings_on_its_first_page()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Settings");

        await ChooseAsync(menu, "All Settings");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.StockAndPurchasing);
    }

    [Test]
    public async Task A_user_sees_only_what_their_rights_let_them_and_no_module_with_nothing_in_it()
    {
        await using var context = AppServices.NewContext().SignedInAs(new SignedInUser(
            2, "line", "Line Lead", false, [new(AccessArea.MaterialTransfers, true, true), new(AccessArea.Items, true, false)]));

        var menu = await OpenAsync(context);

        Modules(menu).Should().Equal("Inventory", "Settings");
        Entries(menu).Should().Equal("Items", "Categories", "Material Transfers");

        await ShowAsync(menu, "Settings");
        Entries(menu).Should().Equal("Stock and Purchasing", "Printing", "My Account", "All Settings", "About");
    }

    [Test]
    public async Task Up_and_Down_go_round_the_modules()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "reports");

        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Settings"));
        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("General"));
        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Settings"));
    }

    [Test]
    public async Task On_an_entry_Up_and_Down_stay_among_the_entries()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "reports");
        await menu.Find(".main-menu-entry").FocusAsync(new FocusEventArgs());

        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        Showing(menu).Should().Be("Reports", "the module changes only from the modules' side");
    }

    [Test]
    public async Task Pointing_at_a_module_shows_its_entries_once_the_pointer_rests_there()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Purchasing").TriggerEventAsync("onmouseenter", new MouseEventArgs());

        await menu.WaitForAssertionAsync(() => Entries(menu).Should().Equal("Purchase Orders", "Suppliers", "Reorder Stock"));
    }

    [Test]
    public async Task A_module_only_crossed_on_the_way_to_an_entry_isnt_shown()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);

        var crossed = menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Purchasing").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        await menu.Find(".main-menu-entries").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        await crossed;

        Showing(menu).Should().Be("Inventory");
    }

    [Test]
    public async Task Opened_under_a_pointer_that_lies_still_it_stays_on_its_module_until_the_pointer_moves()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Purchasing").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        Showing(menu).Should().Be("Inventory");

        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Purchasing"));
    }

    [Test]
    public async Task Pointing_at_another_module_from_an_entry_leaves_the_keys_working()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "reports");
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);
        await menu.Find(".main-menu-entry").FocusAsync(new FocusEventArgs());

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Purchasing").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Purchasing"));
        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Inventory", "the cursor is on the module pointed at, not on the entry that went"));
    }

    [Test]
    public async Task Another_screen_closes_it_but_not_another_record_of_the_same()
    {
        await using var context = AppServices.NewContext();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var menu = await OpenAsync(context);

        await menu.InvokeAsync(() => navigation.NavigateTo("items/42"));
        menu.FindAll(".main-menu").Should().HaveCount(1, "the address only followed the screen's tabs");

        await menu.InvokeAsync(() => navigation.NavigateTo("suppliers"));
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }

    [Test]
    public async Task A_press_outside_closes_it()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);

        await menu.InvokeAsync(menu.Instance.CloseFromPageAsync);

        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }
}
