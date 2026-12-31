using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TinapayanBMS.Components.Layout;
using TinapayanBMS.Components.Tests.Fixtures;

namespace TinapayanBMS.Components.Tests.Layout;

/// <summary>SettingsLayout: Settings' pages down the left, the one at the address beside them under its name.</summary>
public class SettingsLayoutTests
{
    [Test]
    public async Task The_page_at_the_address_is_marked_and_named()
    {
        await using var context = AppServices.NewContext();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("settings/staff");

        var settings = context.Render<SettingsLayout>(p => p.Add(l => l.Body, "<p class=\"page\">Its page</p>"));

        settings.Find(".settings-tab.active").TextContent.Should().Be("Staff");
        settings.Find(".settings-page-header").TextContent.Trim().Should().Be("Staff");
        settings.Find(".settings-tab-page > .page").TextContent.Should().Be("Its page");
    }

    [Test]
    public async Task Every_page_listed_is_one_in_this_layout()
    {
        await using var context = AppServices.NewContext();
        var settings = context.Render<SettingsLayout>();

        var listed = settings.FindAll(".settings-tab").Select(link => "/" + link.GetAttribute("href"));
        var pages = typeof(SettingsLayout).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<LayoutAttribute>()?.LayoutType == typeof(SettingsLayout))
            .SelectMany(type => type.GetCustomAttributes<RouteAttribute>())
            .Select(route => route.Template)
            .Where(address => address != "/settings");

        listed.Should().BeEquivalentTo(pages);
    }
}
