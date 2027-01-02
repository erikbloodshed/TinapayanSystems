using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Settings;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.Components.Tests.Pages.Settings;

/// <summary>The app's own pages (SettingsPages) in the Settings dialog, whose ways are the shared tests' (Shared/tests).</summary>
public class SettingsDialogTests
{
    [Test]
    public async Task An_administrator_is_shown_every_page_by_entry()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();

        (await ListedAsync(context)).Should().Equal(
            "Company: Details, Printing",
            "Stock and Purchasing",
            "Lists: Categories, Departments, Locations, Taxing Schemes, Units of Measure",
            "Personal: My Account, Keyboard",
            "Connections: Connected Applications, Server Certificate",
            "Users: Users, Sign-Ins",
            "Data: Backups, Import and Export, Master Reset",
            "About");
    }

    [Test]
    public async Task Anyone_else_is_shown_none_of_the_servers_own()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        context.SignedInAs(new SignedInUser(2, "ana", "Ana (test)", false, []));

        (await ListedAsync(context)).Should().Equal(
            "Company: Details, Printing",
            "Stock and Purchasing",
            "Lists: Categories, Departments, Locations, Taxing Schemes, Units of Measure",
            "Personal: My Account, Keyboard",
            "About");
    }

    [Test]
    public async Task What_was_typed_to_reset_is_gone_once_the_page_is_left()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();
        await dialog.InvokeAsync(() => sections.OpenAsync(SettingsPages.MasterReset));
        await (await dialog.WaitForElementAsync("#reset-word")).InputAsync("RESET");

        await dialog.InvokeAsync(() => sections.OpenAsync(SettingsPages.Keyboard));
        await dialog.WaitForAssertionAsync(() => dialog.FindAll("#reset-word").Should().BeEmpty());
        await dialog.InvokeAsync(() => sections.OpenAsync(SettingsPages.MasterReset));

        (await dialog.WaitForElementAsync("#reset-word")).GetAttribute("value").Should().BeEmpty();
    }

    // Opened on a page that asks the server for nothing.
    private static async Task<IEnumerable<string>> ListedAsync(BunitContext context)
    {
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();
        await dialog.InvokeAsync(() => sections.OpenAsync(SettingsPages.Keyboard));
        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-page-tab.active").TextContent.Should().Be("Keyboard"));
        dialog.FindAll(".settings-tab").Select(line => line.TextContent).Should().Equal(sections.Entries.Select(entry => entry.Name));
        return sections.Entries.Select(entry => entry.HasTabs ? $"{entry.Name}: {string.Join(", ", entry.Pages.Select(page => page.TabName))}" : entry.Name);
    }
}
