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

    private static Task CloseAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.InvokeAsync(() => strip.Find($"button[aria-label='Close {title}']").ClickAsync(new MouseEventArgs()));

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
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Supplier List"));

        await PickAsync(context, strip, "purchase-orders");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("New order"));

        await ChooseAsync(context, strip, "Home");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home"));
        strip.FindAll(".record-tab-close").Should().BeEmpty("there'd be nothing to show");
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
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home", "Home", "Supplier List"));
        Showing(strip).Should().Be("Supplier List");

        await PlusAsync(strip);
        At(context).Should().Be("home/3", "the address left free is given again");
    }

    [Test]
    public async Task A_screen_another_tab_has_is_gone_to_and_the_Home_its_picked_on_closes()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers", "reports/low-stock");

        await PickAsync(context, strip, "suppliers");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Supplier List"));
        Titles(strip).Should().Equal(["Supplier List", "Low Stock"], "the tab left keeps what it has");

        await PlusAsync(strip);
        await PickAsync(context, strip, "reports/low-stock");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Supplier List", "Low Stock"));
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
        await ClickAsync(strip, "Cake Flour");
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
        (Titles(strip).Contains("Cake Flour"), strip.FindAll(".record-tab").Count, error()).Should().Be((false, WorkspaceState.MostTabs, null));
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

        await ClickAsync(strip, "Supplier List");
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
        await ClickAsync(strip, "New item");
        await strip.InvokeAsync(() => ShownItem(context).Name = "Cake Flour");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => strip.InvokeAsync(() => workspace.StepHistoryAsync(-1)));
        (At(context), workspace.CanGoBack).Should().Be(("items/new/1", true));

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => strip.InvokeAsync(() => workspace.StepHistoryAsync(-1)));
        At(context).Should().Be("reports/low-stock");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "Supplier List"));
        await strip.InvokeAsync(() => workspace.StepHistoryAsync(1));
        ShownItem(context).Name.Should().BeEmpty("what wasn't saved is gone");
    }

    [Test]
    public async Task A_tab_picked_goes_to_its_address()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "items", "reports/low-stock");

        await ClickAsync(strip, "New item");

        At(context).Should().Be("items/new/1");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("New item"));
    }

    [Test]
    public async Task The_tab_showing_closed_gives_way_to_the_one_after_it_or_else_before_and_the_only_one_cant_be()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "suppliers", "purchase-orders");
        await ClickAsync(strip, "Supplier List");

        await CloseAsync(strip, "Supplier List");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "New order"));
        Showing(strip).Should().Be("New order");

        await CloseAsync(strip, "New order");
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
        var title = strip.Find(".record-tab.dirty .record-tab-link").TextContent.Trim();

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => CloseAsync(strip, title));
        At(context).Should().Be("items/new/1", "it's asked of the form in view");
        strip.FindAll(".record-tab.dirty").Should().ContainSingle("Cancel keeps it");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => CloseAsync(strip, title));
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
        Titles().Should().Equal("*Supplier List");
        workspace.OpenHome();
        await navigation.ArriveAsync();
        workspace.Show(workspace.Tabs[0]);
        await navigation.ArriveAsync();

        await navigation.ClickLinkAsync("items/5");
        Titles().Should().Equal("Supplier List", "*Item List", "Home");
        workspace.CanGoBack.Should().BeFalse();
        await navigation.ClickLinkAsync("suppliers/3");
        Titles().Should().Equal("*Supplier List", "Item List", "Home");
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
        error().Should().StartWith("Limit of 9 tabs");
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
        private string _asked = "http://localhost/";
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
                    _asked = ToAbsoluteUri(uri).ToString();
                }
            }
        }

        public async Task ArriveAsync(bool isLink = false)
        {
            await _asking;
            Uri = _asked;
            NotifyLocationChanged(isInterceptedLink: isLink);
        }

        /// <summary>A link of the page's, which the web view asks about, then goes to.</summary>
        public async Task ClickLinkAsync(string address)
        {
            if (await NotifyLocationChangingAsync(ToAbsoluteUri(address).ToString(), null, isNavigationIntercepted: true))
            {
                _asked = ToAbsoluteUri(address).ToString();
                await ArriveAsync(isLink: true);
            }
        }
    }
}
