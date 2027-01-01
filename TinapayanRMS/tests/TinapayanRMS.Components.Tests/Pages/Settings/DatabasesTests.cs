using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.Settings;

namespace TinapayanRMS.Components.Tests.Pages.Settings;

/// <summary>Settings → Databases drawn over its state, with the databases in memory (InMemoryDatabases).</summary>
public class DatabasesTests
{
    [Test]
    public async Task It_lists_the_databases_and_names_the_open_and_installed_ones()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var databases = context.Services.GetRequiredService<InMemoryDatabases>();
        databases.Names.Add("practice");
        databases.OpenName = "practice";

        var page = context.Render<Databases>();

        await page.WaitForAssertionAsync(() => context.Services.GetRequiredService<DatabasesState>().Databases.Should().HaveCount(2));
        page.Find("#open-database").TextContent.Should().Be("practice");
        page.Find("#installed-database").TextContent.Should().Be("tinapayanrms");
    }

    [Test]
    public async Task A_row_clicked_is_the_one_picked_to_open()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        context.Services.GetRequiredService<InMemoryDatabases>().Names.Add("practice");
        var page = context.Render<Databases>();
        var state = context.Services.GetRequiredService<DatabasesState>();
        await page.WaitForAssertionAsync(() => page.FindAll(".form-lines tbody tr:not(.fill-row)").Should().HaveCount(2));
        state.OpenCommand.CanExecute().Should().BeFalse("none is picked");

        await page.FindAll(".form-lines tbody tr").Single(row => row.Children[0].TextContent.Trim() == "practice").Children[0].ClickAsync(new());

        state.SelectedDatabase!.Name.Should().Be("practice");
        state.OpenCommand.CanExecute().Should().BeTrue();
    }
}
