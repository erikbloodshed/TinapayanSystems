using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Components.Shared;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Components.Vim;
using TinapayanRMS.Presentation.RawMaterials;

namespace TinapayanRMS.Components.Tests.Layout;

/// <summary>The window's tabs over the app's own screens: its forms, the links between screens, and the Vim keys. Shared's WorkspaceTabsTests have the rest.</summary>
public class WorkspaceTabsTests
{
    private static string[] Titles(IRenderedComponent<WorkspaceTabs> strip) => [.. strip.FindAll(".record-tab-link").Select(t => t.TextContent.Trim())];

    private static NavigationManager Navigation(BunitContext context) => context.Services.GetRequiredService<NavigationManager>();

    private static string At(BunitContext context) => Navigation(context).ToBaseRelativePath(Navigation(context).Uri);

    /// <summary>The strip on <paramref name="address"/>, in the window's first tab, with the links between the screens.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> StartAsync(BunitContext context, string address)
    {
        Navigation(context).NavigateTo(address);
        _ = context.Services.GetRequiredService<ScreenLinks>();
        var strip = context.Render<WorkspaceTabs>();
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().ContainSingle());
        return strip;
    }

    private static Task ChooseAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, string entry) =>
        strip.InvokeAsync(() => context.Services.GetRequiredService<MainMenuState>()
            .ChooseAsync(context.Services.GetRequiredService<AppMenu>().Entries.First(e => e.Label == entry)));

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
    public async Task New_asks_about_changes_then_starts_in_the_same_tab()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "raw-materials");
        var materials = context.Services.GetRequiredService<RawMaterialsState>();

        // As the screen's page does while it's up.
        using var answers = context.Services.GetRequiredService<Confirmations>().AnswerFor(materials);
        await strip.InvokeAsync(() => materials.Form!.EditingName = "Cake Flour");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => ChooseAsync(context, strip, "New Raw Material"));
        materials.Form!.EditingName.Should().Be("Cake Flour");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => ChooseAsync(context, strip, "New Raw Material"));
        (materials.Form!.EditingName == "Cake Flour", materials.Tabs.All.Count).Should().Be((false, 1));
        strip.FindAll(".record-tab").Should().ContainSingle();
    }

    [Test]
    public async Task What_a_screen_opens_in_another_has_a_tab_beside_it_and_none_with_the_most_open()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "raw-materials");
        IRawMaterialsListHost materials = context.Services.GetRequiredService<RawMaterialsState>();

        await strip.InvokeAsync(() => materials.StartMadeIngredientFromRecipe(5));

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Raw Materials", "Sub-Recipes"));
        At(context).Should().Be("sub-recipes");

        for (var tabs = 2; tabs < WorkspaceState.MostTabs; tabs++)
        {
            await strip.InvokeAsync(() => strip.Find(".workspace-new-tab").ClickAsync(new MouseEventArgs()));
            await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(tabs + 1));
        }

        var at = At(context);
        await strip.InvokeAsync(() => materials.StartMadeIngredientFromRecipe(5));
        (At(context), strip.FindAll(".record-tab").Count).Should().Be((at, WorkspaceState.MostTabs));
    }

    [Test]
    public async Task A_screen_named_in_Vims_command_line_takes_the_tab_showing()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "products");

        await strip.InvokeAsync(() => context.Services.GetRequiredService<VimKeysState>().Run("reports"));

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Product Cost Summary"));
        At(context).Should().Be("reports/product-costs");
    }

    [Test]
    public async Task Every_screen_with_forms_is_one_the_Menu_lists()
    {
        await using var context = AppServices.NewContext();

        context.Services.GetServices<IWorkspaceView>().Select(view => context.Services.GetRequiredService<AppMenu>().ScreenAt(view.Address)?.Address)
            .Should().Equal(["raw-materials", "sub-recipes", "products"], "its tabs are named from the Menu's list");
    }
}
