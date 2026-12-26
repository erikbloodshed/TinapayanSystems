using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Tests.Fixtures;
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

    /// <summary>The strip, once each of <paramref name="addresses"/> has shown, the last of them still.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> OpenAsync(BunitContext context, params string[] addresses)
    {
        Navigation(context).NavigateTo(addresses[0]);
        var strip = context.Render<WorkspaceTabs>();
        foreach (var address in addresses.Skip(1))
        {
            await strip.InvokeAsync(() => Navigation(context).NavigateTo(address));
        }

        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(addresses.Length));
        return strip;
    }

    private static Task ClickAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.FindAll(".record-tab-link").Single(t => t.TextContent.Trim() == title).ClickAsync(new MouseEventArgs());

    private static Task CloseAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.Find($"button[aria-label='Close {title}']").ClickAsync(new MouseEventArgs());

    private static ItemForm BlankItem(BunitContext context) => context.Services.GetRequiredService<ItemsState>().Form!;

    [Test]
    public async Task Each_screen_opened_has_a_tab_in_the_order_they_were_and_the_one_showing_is_marked()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "suppliers", "purchase-orders");

        await strip.InvokeAsync(() => Navigation(context).NavigateTo("suppliers"));

        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Supplier List"));
        Titles(strip).Should().Equal("Low Stock", "Supplier List", "New order");
    }

    [Test]
    public async Task A_screen_with_records_opens_on_a_new_one_whose_tab_it_has()
    {
        await using var context = AppServices.NewContext();

        var strip = await OpenAsync(context, "reports/low-stock", "items");

        Titles(strip).Should().Equal("Low Stock", "New item");
        Showing(strip).Should().Be("New item");
        strip.FindAll(".record-tab")[1].ClassList.Should().Contain("preview");
    }

    [Test]
    public async Task A_tab_picked_goes_to_its_address()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "items", "reports/low-stock");

        await ClickAsync(strip, "New item");

        Navigation(context).Uri.Should().EndWith("/items/new/1");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("New item"));
    }

    [Test]
    public async Task The_screen_showing_closed_gives_way_to_the_tab_before_it()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "suppliers", "purchase-orders");

        await CloseAsync(strip, "New order");

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "Supplier List"));
        Showing(strip).Should().Be("Supplier List");
        Navigation(context).Uri.Should().EndWith("/suppliers");
    }

    [Test]
    public async Task A_screen_thats_the_only_tab_cant_be_closed()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers", "reports/low-stock");
        strip.FindAll(".record-tab-close").Should().HaveCount(2);

        await CloseAsync(strip, "Supplier List");

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock"));
        strip.FindAll(".record-tab-close").Should().BeEmpty();
    }

    [Test]
    public async Task The_last_record_closed_leaves_its_screen_on_a_new_one_while_it_shows_and_takes_it_along_otherwise()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "items");
        await TypeAsync();

        await CloseAnywayAsync();
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "New item"));
        BlankItem(context).Name.Should().BeEmpty();
        Navigation(context).Uri.Should().Contain("/items");

        // From another screen, where it's shown to be asked about, then left again before the answer.
        await TypeAsync();
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("reports/low-stock"));
        var questions = context.Services.GetRequiredService<Confirmations>();
        var closing = CloseAsync(strip, DirtyTitle());
        await strip.WaitForAssertionAsync(() => questions.Question.Should().NotBeNull());
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("reports/low-stock"));
        await strip.InvokeAsync(() => questions.Answer(UnsavedChangesAnswer.DontSave));
        await closing;

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock"));

        async Task TypeAsync()
        {
            await strip.InvokeAsync(() => BlankItem(context).Name = "Cake Flour");
            await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab.dirty").Should().HaveCount(1));
        }

        string DirtyTitle() => strip.Find(".record-tab.dirty .record-tab-link").TextContent.Trim();

        async Task CloseAnywayAsync()
        {
            var asking = context.Services.GetRequiredService<Confirmations>();
            var closed = CloseAsync(strip, DirtyTitle());
            await strip.WaitForAssertionAsync(() => asking.Question.Should().NotBeNull());
            await strip.InvokeAsync(() => asking.Answer(UnsavedChangesAnswer.DontSave));
            await closed;
        }
    }

    [Test]
    public async Task A_new_record_untouched_closes_with_its_screen_and_cant_be_closed_as_the_only_tab()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "reports/low-stock", "items");

        // Its form goes with it: what isn't a change to save, a transfer's From, would still be picked the next time.
        var untouched = BlankItem(context);
        await CloseAsync(strip, "New item");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock"));
        Navigation(context).Uri.Should().EndWith("/reports/low-stock");
        BlankItem(context).Should().NotBeSameAs(untouched);

        // Kept by a double-click, it's still its screen's: nothing brings it back.
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("items"));
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock", "New item"));
        await strip.FindAll(".record-tab")[1].DoubleClickAsync(new MouseEventArgs());
        await CloseAsync(strip, "Low Stock");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("New item"));
        strip.FindAll(".record-tab-close").Should().BeEmpty();
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("suppliers"));
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("New item", "Supplier List"));
        await CloseAsync(strip, "New item");
        await strip.InvokeAsync(() => context.Services.GetRequiredService<ItemsState>().List.SearchText = "x");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Supplier List"));
    }

    [Test]
    public async Task A_record_with_changes_closed_from_another_screen_is_shown_then_asked_about()
    {
        await using var context = AppServices.NewContext();
        var questions = context.Services.GetRequiredService<Confirmations>();
        var strip = await OpenAsync(context, "items", "reports/low-stock");
        await strip.InvokeAsync(() => BlankItem(context).Name = "Cake Flour");
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab.dirty").Should().HaveCount(1));
        var title = strip.Find(".record-tab.dirty .record-tab-link").TextContent.Trim();

        var closing = CloseAsync(strip, title);
        await strip.WaitForAssertionAsync(() => questions.Question.Should().NotBeNull());
        Navigation(context).Uri.Should().EndWith("/items/new/1", "it's asked of the form in view");
        await strip.InvokeAsync(() => questions.Answer(UnsavedChangesAnswer.Cancel));
        await closing;
        strip.FindAll(".record-tab.dirty").Should().HaveCount(1, "Cancel keeps it");

        closing = CloseAsync(strip, title);
        await strip.WaitForAssertionAsync(() => questions.Question.Should().NotBeNull());
        await strip.InvokeAsync(() => questions.Answer(UnsavedChangesAnswer.DontSave));
        await closing;
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("New item", "Low Stock"));
    }

    [Test]
    public async Task Suppliers_with_changes_is_asked_about_and_starts_blank_when_theyre_thrown_away()
    {
        await using var context = AppServices.NewContext();
        var questions = context.Services.GetRequiredService<Confirmations>();
        var suppliers = context.Services.GetRequiredService<SuppliersState>();
        var strip = await OpenAsync(context, "reports/low-stock", "suppliers");
        await strip.InvokeAsync(() => suppliers.Name = "Mills Co");
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab.dirty").Should().HaveCount(1));

        var closing = CloseAsync(strip, "Supplier List");
        await strip.WaitForAssertionAsync(() => questions.Question.Should().Be("Save changes to Mills Co?"));
        await strip.InvokeAsync(() => questions.Answer(UnsavedChangesAnswer.DontSave));
        await closing;

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Low Stock"));
        (suppliers.Name, suppliers.HasEdits).Should().Be((string.Empty, false));
    }

    [Test]
    public async Task A_double_click_keeps_the_preview()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "items");
        strip.FindAll(".preview-glyph").Should().ContainSingle();

        await strip.Find(".record-tab").DoubleClickAsync(new MouseEventArgs());

        await strip.WaitForAssertionAsync(() => strip.Find(".record-tab").ClassList.Should().NotContain("preview"));
        strip.FindAll(".preview-glyph").Should().BeEmpty();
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
        string At() => Navigation(context).ToBaseRelativePath(Navigation(context).Uri);

        await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(1));
        At().Should().Be("suppliers", "round from the last to the first");
        await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(-1));
        At().Should().Be("home");
        await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(-1));
        At().Should().Be("reports/low-stock");

        await strip.InvokeAsync(strip.Instance.CloseFromKeyAsync);
        await strip.WaitForAssertionAsync(() => At().Should().Be("suppliers", "the one before it shows in its place"));
        strip.FindAll(".record-tab").Should().HaveCount(2);
    }

    [Test]
    public async Task The_keys_say_when_the_same_tab_still_shows()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers");

        (await strip.InvokeAsync(() => strip.Instance.StepFromKeyAsync(1))).Should().BeFalse("it's the only one");
        (await strip.InvokeAsync(strip.Instance.CloseFromKeyAsync)).Should().BeFalse("the only one can't be closed");
        strip.FindAll(".record-tab").Should().HaveCount(1);
    }

    // As the web view does it: asked for an address, it tells of it a moment later.
    [Test]
    public async Task A_step_is_done_once_the_window_has_got_there()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = new WorkspaceState(navigation, [], context.Services.GetRequiredService<Confirmations>(), new Notices());
        foreach (var address in (string[])["suppliers", "home"])
        {
            navigation.NavigateTo(address);
            navigation.Arrive();
        }

        var step = workspace.StepAsync(1);
        step.IsCompleted.Should().BeFalse();
        workspace.Tabs.Single(tab => tab.IsShowing).Title.Should().Be("Home");

        navigation.Arrive();
        (await step).Should().BeTrue();
        workspace.Tabs.Single(tab => tab.IsShowing).Address.Should().Be("suppliers");
    }

    [Test]
    public async Task Plus_opens_another_Home_each_time_and_theyre_told_apart()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "home", "suppliers");

        await PlusAsync(strip);
        await PlusAsync(strip);

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home", "Supplier List", "Home", "Home"));
        strip.FindAll(".record-tab-link").Select(tab => tab.GetAttribute("href")).Should().Equal("home", "suppliers", "home/2", "home/3");
        strip.FindAll(".record-tab.active").Should().ContainSingle();

        await strip.FindAll(".record-tab-close")[2].ClickAsync(new MouseEventArgs());
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab-link").Select(tab => tab.GetAttribute("href")).Should().Equal("home", "suppliers", "home/3"));
        await PlusAsync(strip);
        Navigation(context).Uri.Should().EndWith("/home/2", "the address left free is given again");
    }

    [Test]
    public async Task Whats_picked_on_a_Home_takes_its_tab()
    {
        await using var context = AppServices.NewContext();
        var workspace = context.Services.GetRequiredService<WorkspaceState>();
        var strip = await OpenAsync(context, "home", "suppliers");
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("home"));

        await PickAsync("reorder-stock");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Reorder Stock", "Supplier List"));
        Showing(strip).Should().Be("Reorder Stock");

        await PlusAsync(strip);
        await PickAsync("suppliers");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal(["Reorder Stock", "Supplier List"], "one open already has its own tab"));
        Showing(strip).Should().Be("Supplier List");

        Task PickAsync(string address) => strip.InvokeAsync(() =>
        {
            workspace.LeaveHome();
            Navigation(context).NavigateTo(address);
        });
    }

    [Test]
    public async Task Going_to_another_tab_or_opening_from_the_Menu_leaves_Home()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "suppliers", "home");

        await ClickAsync(strip, "Supplier List");
        Titles(strip).Should().Equal("Supplier List", "Home");

        await ClickAsync(strip, "Home");
        await strip.InvokeAsync(() => context.Services.GetRequiredService<MainMenuState>().ChooseAsync(AppMenu.ScreenAt("reorder-stock")!));
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Supplier List", "Home", "Reorder Stock"));
    }

    [Test]
    public async Task Home_from_the_Menu_goes_to_a_Home_open_already()
    {
        await using var context = AppServices.NewContext();
        var menu = context.Services.GetRequiredService<MainMenuState>();
        var strip = await OpenAsync(context, "suppliers");
        await strip.InvokeAsync(() => menu.ChooseAsync(MenuEntry.Home));
        await PlusAsync(strip);
        await strip.FindAll(".record-tab-close")[1].ClickAsync(new MouseEventArgs());

        await strip.InvokeAsync(() => menu.ChooseAsync(MenuEntry.Home));
        Navigation(context).Uri.Should().EndWith("/home/2", "it's showing already");
        await ClickAsync(strip, "Supplier List");
        await strip.InvokeAsync(() => menu.ChooseAsync(MenuEntry.Home));

        Navigation(context).Uri.Should().EndWith("/home/2");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Supplier List", "Home"));
        Showing(strip).Should().Be("Home");
    }

    // The web view tells of Back as of a link clicked.
    [Test]
    public async Task Back_from_a_Home_leaves_its_tab()
    {
        await using var context = AppServices.NewContext();
        var navigation = new LateNavigation();
        using var workspace = new WorkspaceState(navigation, [], context.Services.GetRequiredService<Confirmations>(), new Notices());
        foreach (var address in (string[])["suppliers", "home", "suppliers"])
        {
            navigation.NavigateTo(address);
            navigation.Arrive(isLink: true);
        }

        workspace.Tabs.Select(tab => tab.Title).Should().Equal("Supplier List", "Home");
    }

    /// <summary>The strip with as many tabs as there can be: <paramref name="addresses"/>, then Homes.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> OpenAllAsync(BunitContext context, params string[] addresses)
    {
        var strip = await OpenAsync(context, addresses);
        for (var i = addresses.Length; i < WorkspaceState.MostTabs; i++)
        {
            await PlusAsync(strip);
        }

        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(WorkspaceState.MostTabs));
        return strip;
    }

    /// <summary>The error the window shows, as it changes.</summary>
    private static Func<string?> ErrorOf(BunitContext context)
    {
        string? showing = null;
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => showing = kind == NoticeKind.Error ? message : showing;
        return () => showing;
    }

    [Test]
    public async Task With_the_most_tabs_open_another_is_refused_until_one_closes()
    {
        await using var context = AppServices.NewContext();
        var error = ErrorOf(context);
        var strip = await OpenAllAsync(context, "suppliers");
        var at = Navigation(context).Uri;
        error().Should().BeNull();

        await PlusAsync(strip);
        error().Should().StartWith("Limit of 9 tabs");
        foreach (var address in (string[])["reorder-stock", "purchase-orders", "stock-control"])
        {
            await strip.InvokeAsync(() => Navigation(context).NavigateTo(address));
        }

        await strip.InvokeAsync(() => context.Services.GetRequiredService<MainMenuState>().ChooseAsync(AppMenu.ScreenAt("reorder-stock")!));
        (Navigation(context).Uri, strip.FindAll(".record-tab").Count).Should().Be((at, WorkspaceState.MostTabs));

        await strip.InvokeAsync(() => Navigation(context).NavigateTo("suppliers"));
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Supplier List", "it's open already"));

        await strip.FindAll(".record-tab-close")[^1].ClickAsync(new MouseEventArgs());
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(WorkspaceState.MostTabs - 1));
        error().Should().BeNull("there's room again");
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("reorder-stock"));
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Reorder Stock"));
    }

    [Test]
    public async Task With_the_most_tabs_open_whats_picked_on_a_Home_still_takes_its_tab()
    {
        await using var context = AppServices.NewContext();
        var error = ErrorOf(context);
        var strip = await OpenAllAsync(context, "suppliers");

        await strip.InvokeAsync(() =>
        {
            context.Services.GetRequiredService<WorkspaceState>().LeaveHome();
            Navigation(context).NavigateTo("reorder-stock");
        });

        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Reorder Stock"));
        (strip.FindAll(".record-tab").Count, error()).Should().Be((WorkspaceState.MostTabs, null));
    }

    [Test]
    public async Task With_the_most_tabs_open_New_leaves_a_form_with_changes_as_it_is()
    {
        await using var context = AppServices.NewContext();
        var error = ErrorOf(context);
        var strip = await OpenAllAsync(context, "items");
        var items = context.Services.GetRequiredService<ItemsState>();
        var form = BlankItem(context);

        await strip.InvokeAsync(() => form.Name = "Cake Flour");
        await strip.InvokeAsync(() => items.NewCommand.ExecuteAsync());

        error().Should().StartWith("Limit of 9 tabs");
        (items.Form, form.Name, items.Tabs.All.Count).Should().Be((form, "Cake Flour", 1));

        // Nor does Copy put the cursor in the name of the one showing.
        var isCopied = false;
        items.List.Copied += () => isCopied = true;
        await strip.InvokeAsync(() => items.List.CopyItemCommand.ExecuteAsync(new ItemRow(new ItemSummary(5, "Sugar", null, null, string.Empty, 0m, true, null, null))));
        (items.Form, form.Name, isCopied).Should().Be((form, "Cake Flour", false));

        // From another screen, the Menu's New doesn't leave it for one it can't start.
        await strip.InvokeAsync(() => Navigation(context).NavigateTo("home"));
        var at = Navigation(context).Uri;
        await strip.InvokeAsync(() => context.Services.GetRequiredService<MainMenuState>().ChooseAsync(AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).Single(e => e.Label == "New Item")));
        Navigation(context).Uri.Should().Be(at);
    }

    private static Task PlusAsync(IRenderedComponent<WorkspaceTabs> strip) => strip.Find(".workspace-new-tab").ClickAsync(new MouseEventArgs());

    private sealed class LateNavigation : NavigationManager
    {
        private string _asked = "http://localhost/";

        public LateNavigation() => Initialize("http://localhost/", "http://localhost/");

        protected override void SetNavigationLockState(bool value)
        {
        }

        protected override void NavigateToCore(string uri, NavigationOptions options) => _asked = ToAbsoluteUri(uri).ToString();

        public void Arrive(bool isLink = false)
        {
            Uri = _asked;
            NotifyLocationChanged(isInterceptedLink: isLink);
        }
    }
}
