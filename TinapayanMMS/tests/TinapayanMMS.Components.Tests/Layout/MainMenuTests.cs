using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Suppliers;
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
    public async Task An_entry_opens_its_screen_and_closes_the_Menu()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Purchasing");

        await ChooseAsync(menu, "Supplier List");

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
    public async Task What_an_entry_does_waits_for_Settings_to_be_left()
    {
        await using var context = AppServices.NewContext();
        var orders = context.Services.GetRequiredService<PurchaseOrdersState>();
        var settings = context.Services.GetRequiredService<SettingsSections>();
        var questions = context.Services.GetRequiredService<Confirmations>();
        var form = new TypedPage();
        settings.Open();
        using var held = settings.Hold(form);
        var menu = await OpenAsync(context, "purchase-orders");

        var choosing = ChooseAsync(menu, "Unreceived");
        questions.Question.Should().NotBeNull();
        questions.Answer(UnsavedChangesAnswer.Cancel);
        await choosing;
        (settings.IsOpen, orders.List.Filter).Should().Be((true, null));

        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        choosing = ChooseAsync(menu, "Unreceived");
        questions.Answer(UnsavedChangesAnswer.DontSave);
        await choosing;
        (settings.IsOpen, orders.List.Filter).Should().Be((false, orders.Unreceived), "the screen under it shows already, so no move closes Settings");
    }

    private sealed class TypedPage : ISettingsForm
    {
        public TypedPage() => DiscardCommand = ScreenCommand.Of(() => HasUnsavedChanges = false);

        public bool HasUnsavedChanges { get; private set; } = true;

        public ScreenCommand SaveCommand { get; } = ScreenCommand.Of(() => { });

        public ScreenCommand DiscardCommand { get; }
    }

    [Test]
    public void Each_report_and_screen_is_listed_as_itself_once()
    {
        var screens = AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen).Select(e => e.Address).ToList();

        screens.Should().OnlyHaveUniqueItems("a tab is named after the one entry that is its screen");
        screens.Should().Contain(["reports/stock-on-hand", "reports/stock-card", "reports/consumption", "reports/low-stock", "reports/purchase-order-status"]);
    }

    [Test]
    public async Task Find_has_each_screen_by_the_Menus_name_and_its_tabs()
    {
        await using var context = AppServices.NewContext();
        var found = AppMenu.FoundScreens(context.Services);

        foreach (var screen in AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen))
        {
            QuickFindState.Match(found, screen.Label).Select(r => r.Address).Should().Contain(screen.Address);
            QuickFindState.Match(found, screen.TabName)[0].Address.Should().Be(screen.Address, "it's what its tab reads");
        }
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

        Modules(menu).Should().Equal("General", "Inventory", "Settings");
        Entries(menu).Should().Equal(["Item List", "Categories", "Material Transfers"], "New takes the right to change items");

        await ShowAsync(menu, "Settings");
        Entries(menu).Should().Equal("Stock and Purchasing", "Printing", "My Account", "All Settings", "About");
    }

    [Test]
    public async Task Up_and_Down_go_round_the_modules()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "reports/low-stock");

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
        var menu = await OpenAsync(context, "reports/low-stock");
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

        await menu.WaitForAssertionAsync(() => Entries(menu).Should().Equal(
            "New Purchase Order", "Purchase Order List", "Unreceived", "Recent", "New Supplier", "Supplier List", "Reorder Stock"));
    }

    /// <summary>A clock whose timers never go off: the pointer is on the entries before the module's wait is over, however slow the PC.</summary>
    private sealed class StillClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Unwound();

        private sealed class Unwound : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Test]
    public async Task A_module_only_crossed_on_the_way_to_an_entry_isnt_shown()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton<TimeProvider>(new StillClock());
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
        var menu = await OpenAsync(context, "reports/low-stock");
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
