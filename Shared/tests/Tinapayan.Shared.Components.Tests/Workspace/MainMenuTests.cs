using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Components.Tests.Settings;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;

namespace Tinapayan.Shared.Components.Tests.Workspace;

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
        await using var context = TestBusiness.NewContext();

        context.Render<MainMenu>().Markup.Trim().Should().BeEmpty();
    }

    [Test]
    [Arguments("purchase-orders/42", "Purchasing", "Purchase Order List")]
    [Arguments("items/new/2", "Inventory", "Item List")]
    [Arguments("reports/stock-on-hand", "Reports", "Stock on Hand")]
    public async Task It_opens_on_the_module_of_the_screen_showing_whose_entry_is_marked(string address, string module, string entry)
    {
        await using var context = TestBusiness.NewContext();

        var menu = await OpenAsync(context, address);

        Modules(menu).Should().Equal("General", "Purchasing", "Inventory", "Reports", "Settings");
        Showing(menu).Should().Be(module);
        menu.FindAll(".main-menu-entry[aria-current='page']").Select(e => e.TextContent.Trim()).Should().Equal(entry);
    }

    [Test]
    public async Task An_entry_opens_its_screen_and_closes_the_Menu()
    {
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Purchasing");

        await ChooseAsync(menu, "Supplier List");

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/suppliers");
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }

    [Test]
    public async Task A_page_of_Settings_opens_over_the_screen_showing()
    {
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context, "items/42");
        await ShowAsync(menu, "Settings");

        await ChooseAsync(menu, "Units");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(TestPages.Units);
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/items/42");
    }

    [Test]
    public async Task What_an_entry_does_waits_for_Settings_to_be_left()
    {
        await using var context = TestBusiness.NewContext();
        var started = context.Services.GetRequiredService<TestBusiness.Started>().Names;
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
        (settings.IsOpen, started.Count).Should().Be((true, 0));

        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        choosing = ChooseAsync(menu, "Unreceived");
        questions.Answer(UnsavedChangesAnswer.DontSave);
        await choosing;
        settings.IsOpen.Should().BeFalse("the screen under it shows already, so no move closes it");
        started.Should().Equal("Unreceived");
    }

    private sealed class TypedPage : ISettingsForm
    {
        public TypedPage() => DiscardCommand = ScreenCommand.Of(() => HasUnsavedChanges = false);

        public bool HasUnsavedChanges { get; private set; } = true;

        public ScreenCommand SaveCommand { get; } = ScreenCommand.Of(() => { });

        public ScreenCommand DiscardCommand { get; }
    }

    [Test]
    public async Task All_Settings_opens_Settings_on_its_first_page()
    {
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Settings");

        await ChooseAsync(menu, "All Settings");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(TestPages.Rates);
    }

    [Test]
    public async Task What_isnt_for_the_user_isnt_listed_nor_a_module_with_nothing_else()
    {
        await using var context = TestBusiness.NewContext(isAdministrator: true);

        var menu = await OpenAsync(context);

        Modules(menu).Should().Contain("Administration", "another user has not got the module, whose only entry is an administrator's");
        await ShowAsync(menu, "Administration");
        Entries(menu).Should().Equal("Users");
    }

    [Test]
    public async Task Homes_shortcuts_are_the_entries_marked_for_it_and_do_what_the_Menus_do()
    {
        await using var context = TestBusiness.NewContext();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("home");
        var menu = context.Services.GetRequiredService<AppMenu>();
        var shortcuts = context.Render<HomeShortcuts>(p => p.Add(s => s.Entries, menu.ShortcutsFor(context.Services)));
        shortcuts.FindAll(".home-shortcut").Select(s => s.TextContent.Trim()).Should().Equal("New Purchase Order", "Item List");

        await shortcuts.FindAll(".home-shortcut")[0].ClickAsync(new MouseEventArgs());

        context.Services.GetRequiredService<TestBusiness.Started>().Names.Should().Equal("New");
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/purchase-orders");
    }

    [Test]
    public async Task Up_and_Down_go_round_the_modules()
    {
        await using var context = TestBusiness.NewContext();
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
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context, "reports/low-stock");
        await menu.Find(".main-menu-entry").FocusAsync(new FocusEventArgs());

        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        Showing(menu).Should().Be("Reports", "the module changes only from the modules' side");
    }

    [Test]
    public async Task Pointing_at_a_module_shows_its_entries_once_the_pointer_rests_there()
    {
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context);
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Purchasing").TriggerEventAsync("onmouseenter", new MouseEventArgs());

        await menu.WaitForAssertionAsync(() => Entries(menu).Should().Equal(
            "New Purchase Order", "Purchase Order List", "Unreceived", "Supplier List", "Reorder Stock"));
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
        await using var context = TestBusiness.NewContext();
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
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context);

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Purchasing").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        Showing(menu).Should().Be("Inventory");

        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Purchasing"));
    }

    [Test]
    public async Task Pointing_at_another_module_from_an_entry_leaves_the_keys_working()
    {
        await using var context = TestBusiness.NewContext();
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
        await using var context = TestBusiness.NewContext();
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
        await using var context = TestBusiness.NewContext();
        var menu = await OpenAsync(context);

        await menu.InvokeAsync(menu.Instance.CloseFromPageAsync);

        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }
}
