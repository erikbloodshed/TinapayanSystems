using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Components.Vim;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>The window's tabs over the app's own screens: Items' forms, Suppliers' one, and the Vim keys. Shared's WorkspaceTabsTests have the rest.</summary>
public class WorkspaceTabsTests
{
    private static string[] Titles(IRenderedComponent<WorkspaceTabs> strip) => [.. strip.FindAll(".record-tab-link").Select(t => t.TextContent.Trim())];

    private static NavigationManager Navigation(BunitContext context) => context.Services.GetRequiredService<NavigationManager>();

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
            .ChooseAsync(context.Services.GetRequiredService<AppMenu>().Entries.First(e => e.Label == entry)));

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
    public async Task Every_screen_with_forms_is_one_the_Menu_lists()
    {
        await using var context = AppServices.NewContext();

        context.Services.GetServices<IWorkspaceView>().Select(view => context.Services.GetRequiredService<AppMenu>().ScreenAt(view.Address)?.Address)
            .Should().Equal(context.Services.GetServices<IWorkspaceView>().Select(view => view.Address), "its tabs are named from the Menu's list");
    }

    /// <summary>The error the window shows, as it changes.</summary>
    private static Func<string?> ErrorOf(BunitContext context)
    {
        string? showing = null;
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => showing = kind == NoticeKind.Error ? message : showing;
        return () => showing;
    }
}
