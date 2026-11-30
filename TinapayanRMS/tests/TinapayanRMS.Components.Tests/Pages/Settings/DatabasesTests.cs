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
        page.FindAll(".settings-tab").Select(tab => tab.TextContent).Should().ContainInOrder("Databases", "Backups");
    }
}
