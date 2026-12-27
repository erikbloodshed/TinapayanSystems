using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Components.Vim;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>WorkspaceState and its strip: which tabs there are, what shows as one is picked or closed, and what's asked first.</summary>
public class WorkspaceTabsTests
{
    private static string[] Titles(IRenderedComponent<WorkspaceTabs> strip) => [.. strip.FindAll(".record-tab-link").Select(t => t.TextContent.Trim())];

    private static string? Showing(IRenderedComponent<WorkspaceTabs> strip) => strip.FindAll(".record-tab.active .record-tab-link").SingleOrDefault()?.TextContent.Trim();

    private static NavigationManager Navigation(BunitContext context) => context.Services.GetRequiredService<NavigationManager>();

    private static Task ClickAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.InvokeAsync(() => strip.FindAll(".record-tab-link").Single(t => t.TextContent.Trim() == title).ClickAsync(new MouseEventArgs()));

    private static string?[] Tooltips(IRenderedComponent<WorkspaceTabs> strip) => [.. strip.FindAll(".record-tab").Select(t => t.GetAttribute("data-title"))];

    private static Task CloseAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.InvokeAsync(() => strip.FindAll(".record-tab").Single(t => t.TextContent.Trim() == title).QuerySelector(".record-tab-close")!.ClickAsync(new MouseEventArgs()));

    /// <summary>The strip on <paramref name="address"/>, in the window's first tab.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> StartAsync(BunitContext context, string address)
    {
        Navigation(context).NavigateTo(address);
        var strip = context.Render<WorkspaceTabs>();
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().ContainSingle());
        return strip;
    }

    /// <summary>The strip with a tab for each of <paramref name="addresses"/>, each added by the + but the first, the last one showing.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> OpenAsync(BunitContext context, params string[] addresses)
    {
        var strip = await StartAsync(context, addresses[0]);
        foreach (var address in addresses.Skip(1))
        {
            await PlusAsync(strip);
            await PickAsync(context, strip, address);
        }

        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(addresses.Length));
        return strip;
    }

    private static WorkspaceState Workspace(BunitContext context) => context.Services.GetRequiredService<WorkspaceState>();

    private static Task<bool> PickAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, string address) =>
        strip.InvokeAsync(() => Workspace(context).OpenAsync(address));

    private static Task PlusAsync(IRenderedComponent<WorkspaceTabs> strip) => strip.InvokeAsync(() => strip.Find(".workspace-new-tab").ClickAsync(new MouseEventArgs()));

    private static Task ChooseAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, string entry) =>
        strip.InvokeAsync(() => context.Services.GetRequiredService<MainMenuState>()
            .ChooseAsync(AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).First(e => e.Label == entry)));

    private static ItemForm ShownItem(BunitContext context) => context.Services.GetRequiredService<ItemsState>().Form!;

    private static string At(BunitContext context) => Navigation(context).ToBaseRelativePath(Navigation(context).Uri);

    /// <summary>Does what asks about unsaved changes, and answers <paramref name="answer"/>.</summary>
    private static async Task AnsweringAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, UnsavedChangesAnswer answer, Func<Task> asks)
    {
        var questions = context.Services.GetRequiredService<Confirmations>();
        var asking = asks();
        for (var tries = 0; questions.Question is null && tries < 300; tries++)
        {
            await Task.Delay(10);
        }

        await strip.InvokeAsync(() => questions.Answer(answer));
        await asking;
    }

    [Test]
    public async Task Whats_picked_takes_the_tab_showing_wherever_its_picked()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "home");

        await ChooseAsync(context, strip, "Supplier List");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Suppliers"));

        await PickAsync(context, strip, "purchase-orders");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Purchase Orders"));

        await ChooseAsync(context, strip, "Home");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home"));
        strip.FindAll(".record-tab-close").Should().BeEmpty("there'd be nothing to show");
    }

    [Test]
    public async Task A_tab_keeps_its_screens_name_and_its_tooltip_says_which_record_it_has()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "purchase-orders", "items");
        Titles(strip).Should().Equal("Low Stock", "Purchase Orders", "Items");
        Tooltips(strip).Should().Equal("Low Stock", "Purchase Orders: New order", "Items: New item");

        await strip.InvokeAsync(() => ShownItem(context).Name = "Cake Flour");

        await strip.WaitForAssertionAsync(() => Tooltips(strip)[2].Should().Be("Items: Cake Flour (unsaved changes)"));
        Titles(strip).Should().Equal("Low Stock", "Purchase Orders", "Items");
        strip.FindAll(".record-tab.active [aria-label]").Select(e => e.GetAttribute("aria-label")).Should().Equal("Items: Cake Flour", "Close Items: Cake Flour");
    }

    [Test]
    public async Task The_buttons_that_scroll_the_tabs_are_the_pages_to_show()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "home");

        // Where workspace-tabs.js looks for the tabs, the buttons and the +.
        strip.FindAll("nav.workspace-tabs > .workspace-tabs-view > .record-tabs:first-child > .record-tab").Should().ContainSingle();
        var buttons = strip.Find("nav.workspace-tabs > .workspace-tabs-scroll");
        buttons.HasAttribute("hidden").Should().BeTrue("only the page knows whether the tabs fit");
        buttons.Children.Select(b => b.GetAttribute("aria-label")).Should().Equal("Scroll Left", "Scroll Right");
        buttons.NextElementSibling!.ClassList.Should().Contain("workspace-new-tab");
    }

    [Test]
    public async Task The_tab_showing_is_scrolled_to_as_it_comes_to_show_and_as_its_name_changes_and_not_as_another_closes()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers", "reports/low-stock");
        int Scrolls() => context.JSInterop.Invocations["tinapayan.scrollIntoView"].Count;
        var before = Scrolls();

        await PlusAsync(strip);
        await strip.WaitForAssertionAsync(() => Scrolls().Should().Be(before + 1));

        await CloseAsync(strip, "Suppliers");
        await PickAsync(context, strip, "purchase-orders");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "Purchase Orders"));
        await strip.WaitForAssertionAsync(() => Scrolls().Should().Be(before + 2, "its longer name's end and its ✕ could be out of sight"));
    }

    [Test]
    public async Task Only_the_plus_adds_a_tab_a_Home_after_the_rest()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "home");
        await PlusAsync(strip);
        await PlusAsync(strip);

        strip.FindAll(".record-tab-link").Select(tab => tab.GetAttribute("href")).Should().Equal("home", "home/2", "home/3");
        await PickAsync(context, strip, "suppliers");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home", "Home", "Suppliers"));
        Showing(strip).Should().Be("Suppliers");

        await PlusAsync(strip);
        At(context).Should().Be("home/3", "the address left free is given again");
    }

    [Test]
    public async Task A_screen_another_tab_has_is_gone_to_and_the_Home_its_picked_on_closes()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers", "reports/low-stock");

        await PickAsync(context, strip, "suppliers");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Suppliers"));
        Titles(strip).Should().Equal(["Suppliers", "Low Stock"], "the tab left keeps what it has");

        await PlusAsync(strip);
        await PickAsync(context, strip, "reports/low-stock");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Suppliers", "Low Stock"));
        Showing(strip).Should().Be("Low Stock");
    }

    [Test]
    public async Task Changes_are_asked_about_before_another_screen_takes_the_tab_and_not_before_another_tab_shows()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "items");
        var form = ShownItem(context);
        await strip.InvokeAsync(() => form.Name = "Cake Flour");

        await ClickAsync(strip, "Low Stock");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Low Stock"));
        await ClickAsync(strip, "Items");
        (ShownItem(context), form.Name).Should().Be((form, "Cake Flour"));

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => ChooseAsync(context, strip, "Reorder Stock"));
        (ShownItem(context), form.Name, Titles(strip).Length).Should().Be((form, "Cake Flour", 2), "Cancel stays");
        At(context).Should().Be("items/new/1");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => ChooseAsync(context, strip, "Reorder Stock"));
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "Reorder Stock"));
        ShownItem(context).Should().NotBeSameAs(form);
        ShownItem(context).Name.Should().BeEmpty();
    }

    [Test]
    public async Task A_screen_named_in_Vims_command_line_takes_the_tab_showing_with_the_most_open_too()
    {
        await using var context = AppServices.NewContext();
        var error = ErrorOf(context);
        var strip = await OpenAsync(context, [.. Enumerable.Repeat("home", WorkspaceState.MostTabs - 1), "items"]);
        await strip.InvokeAsync(() => ShownItem(context).Name = "Cake Flour");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () =>
            strip.InvokeAsync(() => context.Services.GetRequiredService<VimKeysState>().Run("stock")));

        await strip.WaitForAssertionAsync(() => At(context).Should().Be("stock-control/wastage"));
        (Titles(strip).Contains("Items"), strip.FindAll(".record-tab").Count, error()).Should().Be((false, WorkspaceState.MostTabs, null));
    }

    [Test]
    public async Task New_asks_about_changes_then_starts_in_the_same_tab()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "items");

        // As the screen's page does while it's up.
        using var answers = context.Services.GetRequiredService<Confirmations>().AnswerFor(context.Services.GetRequiredService<ItemsState>());
        await strip.InvokeAsync(() => ShownItem(context).Name = "Cake Flour");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => ChooseAsync(context, strip, "New Item"));
        ShownItem(context).Name.Should().Be("Cake Flour");

        // Nor does Copy put the cursor in the name of the one showing.
        var items = context.Services.GetRequiredService<ItemsState>();
        var isCopied = false;
        items.List.Copied += () => isCopied = true;
        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => strip.InvokeAsync(() =>
            items.List.CopyItemCommand.ExecuteAsync(new ItemRow(new ItemSummary(5, "Sugar", null, null, string.Empty, 0m, true, null, null)))));
        (ShownItem(context).Name, isCopied).Should().Be(("Cake Flour", false));

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => ChooseAsync(context, strip, "New Item"));
        (ShownItem(context).Name, items.Tabs.All.Count).Should().Be((string.Empty, 1));
        strip.FindAll(".record-tab").Should().ContainSingle();
    }

    [Test]
    public async Task Suppliers_with_changes_starts_blank_the_next_time_when_theyre_thrown_away()
    {
        await using var context = AppServices.NewContext();
        var suppliers = context.Services.GetRequiredService<SuppliersState>();
        var strip = await StartAsync(context, "suppliers");
        await strip.InvokeAsync(() => suppliers.Name = "Mills Co");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => PickAsync(context, strip, "home"));

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home"));
        (suppliers.Name, suppliers.HasEdits).Should().Be((string.Empty, false));
    }

    [Test]
    public async Task Each_tab_goes_back_and_forward_through_its_own()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "home");
        var workspace = Workspace(context);
        (workspace.CanGoBack, workspace.CanGoForward).Should().Be((false, false));
        await PickAsync(context, strip, "suppliers");
        await PickAsync(context, strip, "reports/low-stock");

        await StepAsync(-1);
        (At(context), workspace.CanGoBack, workspace.CanGoForward).Should().Be(("suppliers", true, true));

        await PlusAsync(strip);
        (workspace.CanGoBack, workspace.CanGoForward).Should().Be((false, false), "a new tab has been nowhere");
        await PickAsync(context, strip, "reorder-stock");
        await StepAsync(-1);
        At(context).Should().Be("home", "the first tab is no longer at one");

        await ClickAsync(strip, "Suppliers");
        await StepAsync(1);
        (At(context), workspace.CanGoForward).Should().Be(("reports/low-stock", false));
        await StepAsync(-1);
        await StepAsync(-1);
        At(context).Should().Be("home/2", "the other tab is at home");
        await PickAsync(context, strip, "reorder-stock");
        workspace.CanGoForward.Should().BeFalse("what's picked is the end of it");
        Titles(strip).Should().Equal("Reorder Stock", "Home");

        Task StepAsync(int by) => strip.InvokeAsync(() => workspace.StepHistoryAsync(by));
    }

    [Test]
    public async Task Back_goes_past_what_another_tab_has_and_asks_about_changes()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "reports/low-stock");
        var workspace = Workspace(context);
        await PickAsync(context, strip, "suppliers");
        await PickAsync(context, strip, "items");
        await PlusAsync(strip);
        await PickAsync(context, strip, "suppliers");
        await ClickAsync(strip, "Items");
        await strip.InvokeAsync(() => ShownItem(context).Name = "Cake Flour");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => strip.InvokeAsync(() => workspace.StepHistoryAsync(-1)));
        (At(context), workspace.CanGoBack).Should().Be(("items/new/1", true));

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => strip.InvokeAsync(() => workspace.StepHistoryAsync(-1)));
        At(context).Should().Be("reports/low-stock");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "Suppliers"));
        await strip.InvokeAsync(() => workspace.StepHistoryAsync(1));
        ShownItem(context).Name.Should().BeEmpty("what wasn't saved is gone");
    }

    [Test]
    public async Task A_tab_picked_goes_to_its_address()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "items", "reports/low-stock");

        await ClickAsync(strip, "Items");

        At(context).Should().Be("items/new/1");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Items"));
    }

    [Test]
    public async Task The_tab_showing_closed_gives_way_to_the_one_after_it_or_else_before_and_the_only_one_cant_be()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "suppliers", "purchase-orders");
        await ClickAsync(strip, "Suppliers");

        await CloseAsync(strip, "Suppliers");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "Purchase Orders"));
        Showing(strip).Should().Be("Purchase Orders");

        await CloseAsync(strip, "Purchase Orders");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock"));
        At(context).Should().Be("reports/low-stock");
        strip.FindAll(".record-tab-close").Should().BeEmpty();
        (await strip.InvokeAsync(strip.Instance.CloseFromKeyAsync)).Should().BeFalse();
    }

    [Test]
    public async Task One_with_changes_closed_from_another_is_shown_then_asked_about()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "items", "reports/low-stock");
        var form = ShownItem(context);
        await strip.InvokeAsync(() => form.Name = "Cake Flour");
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab.dirty").Should().ContainSingle());

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => CloseAsync(strip, "Items"));
        At(context).Should().Be("items/new/1", "it's asked of the form in view");
        strip.FindAll(".record-tab.dirty").Should().ContainSingle("Cancel keeps it");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => CloseAsync(strip, "Items"));
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock"));
        ShownItem(context).Should().NotBeSameAs(form);
    }

    [Test]
    public async Task Every_screen_with_forms_is_one_the_Menu_lists()
    {
        await using var context = AppServices.NewContext();

        context.Services.GetServices<IWorkspaceView>().Select(view => AppMenu.ScreenAt(view.Address)?.Address)
            .Should().Equal(context.Services.GetServices<IWorkspaceView>().Select(view => view.Address), "its tabs are named from the Menu's list");
    }

    [Test]
    public async Task The_keys_go_round_the_tabs_and_close_the_one_showing()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers", "reports/low-stock", "home");

        await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(1));
        At(context).Should().Be("suppliers", "round from the last to the first");
        await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(-1));
        At(context).Should().Be("home");
        await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(-1));
        At(context).Should().Be("reports/low-stock");

        await strip.InvokeAsync(strip.Instance.CloseFromKeyAsync);
        await strip.WaitForAssertionAsync(() => At(context).Should().Be("home"));
        strip.FindAll(".record-tab").Should().HaveCount(2);

        await strip.InvokeAsync(strip.Instance.CloseFromKeyAsync);
        (await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(1))).Should().BeFalse("it's the only one");
        (await strip.InvokeAsync(() => strip.Instance.StepHistoryFromKeyAsync(-1))).Should().BeFalse("it has been nowhere else");
    }

    private static WorkspaceState WorkspaceOver(NavigationManager navigation, BunitContext context, Notices? notices = null, params IWorkspaceView[] views) =>
        new(navigation, views, context.Services.GetRequiredService<Confirmations>(), notices ?? new Notices(), context.Services.GetRequiredService<SettingsSections>());

    // As the web view does it: asked for an address, it tells of it a moment later.
    [Test]
    public async Task A_step_is_done_once_the_window_has_got_there()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = WorkspaceOver(navigation, context);
        navigation.NavigateTo("suppliers");
        await navigation.ArriveAsync();
        workspace.OpenHome();
        await navigation.ArriveAsync();

        var step = workspace.StepAsync(1);
        step.IsCompleted.Should().BeFalse();
        workspace.Tabs.Single(tab => tab.IsShowing).Title.Should().Be("Home");

        await navigation.ArriveAsync();
        (await step).Should().BeTrue();
        workspace.Tabs.Single(tab => tab.IsShowing).Address.Should().Be("suppliers");
    }

    /// <summary>A screen with one form, whose changes are thrown away each time they're asked about.</summary>
    private sealed class Sheet : IWorkspaceView, IUnsavedChangesScreen
    {
        public int Asked { get; private set; }

        public bool HasUnsavedChanges { get; set; }

        public Task<bool> ResolveUnsavedChangesAsync(bool revert)
        {
            Asked++;
            return Task.FromResult(true);
        }

        public string Address => "suppliers";

        public IReadOnlyList<WorkspaceRecord> Records => [];

        public IUnsavedChangesScreen Form => this;

        public bool IsDeleted(int id) => false;

        public object? ShowBlank(Func<object, bool> isTaken) => null;

        public Func<bool>? MayAddTab
        {
            set { }
        }

        public event Action? Changed
        {
            add { }
            remove { }
        }
    }

    /// <summary>A window with a report in its first tab, and <paramref name="sheet"/> in its second, which shows unless a Home is after it.</summary>
    private static async Task<WorkspaceState> ShowAsync(Sheet sheet, LateNavigation navigation, BunitContext context, bool isHomeLast = false)
    {
        var workspace = WorkspaceOver(navigation, context, null, sheet);
        navigation.NavigateTo("reports/low-stock");
        await navigation.ArriveAsync();
        workspace.OpenHome();
        await navigation.ArriveAsync();
        navigation.NavigateTo("suppliers");
        await navigation.ArriveAsync();
        if (isHomeLast)
        {
            workspace.OpenHome();
            await navigation.ArriveAsync();
        }

        workspace.Tabs.Select(tab => tab.Title).Should().Equal(["Low Stock", "Suppliers", .. isHomeLast ? ["Home"] : Array.Empty<string>()]);
        return workspace;
    }

    // Given up on after a second, as a step is, it stayed, and asked again about what was thrown away.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_tab_closed_goes_as_a_slow_window_leaves_it_and_asks_once(bool isClosedAgain)
    {
        await using var context = AppServices.NewContext();
        var (sheet, navigation) = (new Sheet { HasUnsavedChanges = true }, new LateNavigation());
        using var workspace = await ShowAsync(sheet, navigation, context);

        (await workspace.CloseShowingAsync()).Should().BeFalse("the window is still on it");
        var again = isClosedAgain ? workspace.CloseShowingAsync() : Task.FromResult(true);
        await navigation.ArriveAsync();

        (await again, sheet.Asked).Should().Be((true, 1));
        workspace.Tabs.Should().ContainSingle().Which.Address.Should().Be("reports/low-stock");
    }

    // Asked about before the window had got to it, it went, and what it showed came back in the place of the one that showed.
    [Test]
    public async Task One_with_changes_closed_from_another_goes_from_a_slow_window_too()
    {
        await using var context = AppServices.NewContext();
        var (sheet, navigation) = (new Sheet { HasUnsavedChanges = true }, new LateNavigation());
        using var workspace = await ShowAsync(sheet, navigation, context);
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();

        await workspace.CloseAsync(workspace.Tabs[1]);
        await navigation.ArriveAsync();

        sheet.Asked.Should().Be(1);
        workspace.Tabs.Should().ContainSingle().Which.Address.Should().Be("reports/low-stock");
    }

    // The one the window was on its way to went at once, and what it showed came back in the first one's tab.
    [Test]
    public async Task Two_tabs_closed_one_after_the_other_both_go_from_a_slow_window()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = await ShowAsync(new Sheet(), navigation, context, isHomeLast: true);
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();

        var (first, second) = (workspace.CloseAsync(workspace.Tabs[0]), workspace.CloseAsync(workspace.Tabs[1]));
        await navigation.ArriveAsync();

        (await first, await second).Should().Be((true, true));
        workspace.Tabs.Should().ContainSingle().Which.Title.Should().Be("Home");
    }

    [Test]
    public async Task What_the_user_goes_to_as_a_tab_closes_is_what_shows()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = await ShowAsync(new Sheet(), navigation, context, isHomeLast: true);
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();

        var closing = workspace.CloseAsync(workspace.Tabs[0]);
        workspace.Show(workspace.Tabs[2]);
        await navigation.ArriveAsync();

        (await closing).Should().BeTrue();
        workspace.Tabs.Select(tab => (tab.Title, tab.IsShowing)).Should().Equal(("Suppliers", false), ("Home", true));
    }

    // Planned for the tab closing, it took the next one's place; the screen closed, picked again, went all the same.
    [Test]
    [Arguments("items")]
    [Arguments("suppliers")]
    public async Task Whats_picked_before_the_window_has_left_a_closed_tab_shows_in_it(string picked)
    {
        await using var context = AppServices.NewContext();
        var (sheet, navigation) = (new Sheet { HasUnsavedChanges = true }, new LateNavigation());
        using var workspace = await ShowAsync(sheet, navigation, context);

        var closing = workspace.CloseShowingAsync();
        await workspace.OpenAsync(picked);
        await navigation.ArriveAsync();

        (await closing, sheet.Asked).Should().Be((false, 1));
        workspace.Tabs.Select(tab => (tab.Address, tab.IsShowing)).Should().Equal(("reports/low-stock", false), (picked, true));
    }

    [Test]
    public async Task A_closed_tab_gone_back_to_before_the_window_has_left_it_stays_and_asks_the_next_time()
    {
        await using var context = AppServices.NewContext();
        var (sheet, navigation) = (new Sheet { HasUnsavedChanges = true }, new LateNavigation());
        using var workspace = await ShowAsync(sheet, navigation, context);

        var closing = workspace.CloseShowingAsync();
        workspace.Show(workspace.Tabs[1]);
        await navigation.ArriveAsync();
        (await closing).Should().BeFalse();
        workspace.Tabs.Select(tab => (tab.Title, tab.IsShowing)).Should().Equal(("Low Stock", false), ("Suppliers", true));

        closing = workspace.CloseShowingAsync();
        await navigation.ArriveAsync();
        (await closing, sheet.Asked).Should().Be((true, 2));
    }

    // Marked as closed all the same, it took what was typed in it later along, asking nothing.
    [Test]
    public async Task A_tab_closed_as_the_window_locks_stays_and_asks_the_next_time()
    {
        await using var context = AppServices.NewContext();
        var (sheet, navigation, isLocked) = (new Sheet { HasUnsavedChanges = true }, new LateNavigation(), false);
        using var guard = navigation.RegisterLocationChangingHandler(move =>
        {
            if (isLocked)
            {
                move.PreventNavigation();
            }

            return ValueTask.CompletedTask;
        });
        using var workspace = await ShowAsync(sheet, navigation, context);

        isLocked = true;
        (await workspace.CloseShowingAsync()).Should().BeFalse();
        isLocked = false;
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();
        workspace.Tabs.Select(tab => (tab.Title, tab.IsShowing)).Should().Equal(("Low Stock", true), ("Suppliers", false));

        await workspace.CloseAsync(workspace.Tabs[1]);
        sheet.Asked.Should().Be(2);
    }

    [Test]
    public async Task A_background_tab_closed_as_the_window_goes_to_it_leaves_the_one_showing_in_front()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = await ShowAsync(new Sheet(), navigation, context, isHomeLast: true);
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();

        workspace.Show(workspace.Tabs[1]);
        var closing = workspace.CloseAsync(workspace.Tabs[1]);
        await navigation.ArriveAsync();

        (await closing).Should().BeTrue();
        workspace.Tabs.Select(tab => (tab.Title, tab.IsShowing)).Should().Equal(("Low Stock", true), ("Home", false));
    }

    // Saved, it waits for its page to go to its own address; what was typed meanwhile went with it.
    [Test]
    public async Task A_new_order_saved_to_close_and_typed_in_before_its_page_has_its_address_stays()
    {
        await using var context = AppServices.NewContext();
        var (order, navigation) = (new NewOrder(), new LateNavigation());
        using var workspace = WorkspaceOver(navigation, context, null, order);
        navigation.NavigateTo("reports/low-stock");
        await navigation.ArriveAsync();
        workspace.OpenHome();
        await navigation.ArriveAsync();
        navigation.NavigateTo("purchase-orders/new/1");
        await navigation.ArriveAsync();

        var closing = workspace.CloseShowingAsync();
        order.HasUnsavedChanges = true;
        (await closing).Should().BeFalse();
        await navigation.ArriveAsync();

        workspace.Tabs.Select(tab => (tab.Address, tab.IsShowing, tab.IsDirty)).Should().Equal(("reports/low-stock", false, false), ("purchase-orders/7", true, true));
    }

    // Its page's move to its own address, made once the window is there, counted as the user's, and the window came back to it.
    [Test]
    public async Task A_new_order_saved_to_close_goes_though_its_page_has_yet_to_go_to_its_address()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = WorkspaceOver(navigation, context, null, new NewOrder());
        navigation.NavigateTo("purchase-orders/new/1");
        await navigation.ArriveAsync();
        workspace.OpenHome();
        await navigation.ArriveAsync();

        await workspace.CloseAsync(workspace.Tabs[0]);
        navigation.NavigateTo("purchase-orders/7", new NavigationOptions { ReplaceHistoryEntry = true, HistoryEntryState = AddressMove.Replaced });
        await navigation.ArriveAsync();

        workspace.Tabs.Should().ContainSingle().Which.Title.Should().Be("Home");
    }

    /// <summary>A new order, saved when it's asked about: its address is its own then, and its page has yet to go there.</summary>
    private sealed class NewOrder : IWorkspaceView, IUnsavedChangesScreen
    {
        private int _id;

        public bool HasUnsavedChanges { get; set; } = true;

        public Task<bool> ResolveUnsavedChangesAsync(bool revert)
        {
            (_id, HasUnsavedChanges) = (7, false);
            return Task.FromResult(true);
        }

        public string Address => "purchase-orders";

        public IReadOnlyList<WorkspaceRecord> Records =>
            [new(this, "Order", _id == 0 ? "purchase-orders/new/1" : $"purchase-orders/{_id}", IsKept: false, this, IsBlank: false, _ => { }, () => { })];

        public IUnsavedChangesScreen? Form => null;

        public bool IsDeleted(int id) => false;

        public object ShowBlank(Func<object, bool> isTaken) => this;

        public Func<bool>? MayAddTab
        {
            set { }
        }

        public event Action? Changed
        {
            add { }
            remove { }
        }
    }

    [Test]
    public async Task A_tab_typed_in_before_the_window_has_left_it_stays_with_its_changes()
    {
        await using var context = AppServices.NewContext();
        var (sheet, navigation) = (new Sheet(), new LateNavigation());
        using var workspace = await ShowAsync(sheet, navigation, context);

        var closing = workspace.CloseShowingAsync();
        sheet.HasUnsavedChanges = true;
        await navigation.ArriveAsync();

        (await closing).Should().BeFalse();
        workspace.Tabs.Select(tab => (tab.Title, tab.IsShowing, tab.IsDirty)).Should().Equal(("Low Stock", true, false), ("Suppliers", false, true));
    }

    [Test]
    public async Task A_link_in_a_screen_opens_beside_it_and_one_on_a_Home_takes_its_tab()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = WorkspaceOver(navigation, context);
        string[] Titles() => [.. workspace.Tabs.Select(tab => (tab.IsShowing ? "*" : null) + tab.Title)];
        navigation.NavigateTo("home");
        await navigation.ArriveAsync();

        await navigation.ClickLinkAsync("suppliers");
        Titles().Should().Equal("*Suppliers");
        workspace.OpenHome();
        await navigation.ArriveAsync();
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();

        await navigation.ClickLinkAsync("items/5");
        Titles().Should().Equal("Suppliers", "*Items", "Home");
        workspace.CanGoBack.Should().BeFalse();
        await navigation.ClickLinkAsync("suppliers/3");
        Titles().Should().Equal("*Suppliers", "Items", "Home");
    }

    /// <summary>The error the window shows, as it changes.</summary>
    private static Func<string?> ErrorOf(BunitContext context)
    {
        string? showing = null;
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => showing = kind == NoticeKind.Error ? message : showing;
        return () => showing;
    }

    [Test]
    public async Task With_the_most_tabs_open_another_is_refused_until_one_closes_and_whats_picked_still_takes_the_one_showing()
    {
        await using var context = AppServices.NewContext();
        var error = ErrorOf(context);
        var strip = await OpenAsync(context, ["suppliers", .. Enumerable.Repeat("home", WorkspaceState.MostTabs - 1)]);
        error().Should().BeNull();

        var at = At(context);
        await PlusAsync(strip);
        error().Should().StartWith("Limit of 20 tabs");
        await PickAsync(context, strip, "reorder-stock");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Reorder Stock"));
        await strip.InvokeAsync(() => Workspace(context).OpenBeside("items/5"));
        (At(context), strip.FindAll(".record-tab").Count).Should().Be(("reorder-stock", WorkspaceState.MostTabs));
        at.Should().StartWith("home/");

        await strip.FindAll(".record-tab-close")[1].ClickAsync(new MouseEventArgs());
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(WorkspaceState.MostTabs - 1));
        error().Should().BeNull("there's room again");
        await strip.InvokeAsync(() => Workspace(context).OpenBeside("items/5"));
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(WorkspaceState.MostTabs));
    }

    private sealed class LateNavigation : NavigationManager
    {
        private readonly Queue<string> _asked = [];
        private Task _asking = Task.CompletedTask;

        public LateNavigation() => Initialize("http://localhost/", "http://localhost/");

        protected override void SetNavigationLockState(bool value)
        {
        }

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            _asking = AskAsync();

            async Task AskAsync()
            {
                if (await NotifyLocationChangingAsync(ToAbsoluteUri(uri).ToString(), options.HistoryEntryState, isNavigationIntercepted: false))
                {
                    _asked.Enqueue(ToAbsoluteUri(uri).ToString());
                }
            }
        }

        /// <summary>Makes the moves asked for, each in its turn, as the web view does.</summary>
        public async Task ArriveAsync(bool isLink = false)
        {
            await _asking;
            while (_asked.TryDequeue(out var address))
            {
                Uri = address;
                NotifyLocationChanged(isInterceptedLink: isLink);
            }
        }

        /// <summary>A link of the page's, which the web view asks about, then goes to.</summary>
        public async Task ClickLinkAsync(string address)
        {
            if (await NotifyLocationChangingAsync(ToAbsoluteUri(address).ToString(), null, isNavigationIntercepted: true))
            {
                _asked.Enqueue(ToAbsoluteUri(address).ToString());
                await ArriveAsync(isLink: true);
            }
        }
    }
}
