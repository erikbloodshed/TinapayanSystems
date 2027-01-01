using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Testing.Components;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Components.Pages.Settings;
using TinapayanSMS.Components.Tests.Fixtures;

namespace TinapayanSMS.Components.Tests.Pages.Settings;

/// <summary>The app's own pages (SettingsPages) in the Settings dialog, whose ways are the shared tests' (Shared/tests).</summary>
public class SettingsDialogTests
{
    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IPrintSettingsRepository>(new InMemoryPrintSettings());
        context.Services.AddSingleton<IDatabaseBackups>(new EmptyBackups());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        return context.RenderingAsTheWebView();
    }

    [Test]
    public async Task It_lists_the_pages_by_group_and_opens_on_Sales_and_Dates()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();

        await dialog.InvokeAsync(() => sections.Open());

        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-tab.active").TextContent.Should().Be("Sales and Dates"));
        dialog.FindAll(".settings-group, .settings-tab").Select(line => line.TextContent).Should().Equal(
            "Business", "Sales and Dates", "Printing", "Lists", "Product Categories", "Personal", "Keyboard", "System", "Password and Lock", "Backups", "About");
    }

    [Test]
    public async Task The_pages_drawn_with_no_database_each_draw_under_their_own_heading()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();

        foreach (var (page, text) in new (SettingsPage, string)[]
                 {
                     (SettingsPages.Printing, "On Each Printout"),
                     (SettingsPages.Keyboard, "Vim keys"),
                     (SettingsPages.Backups, "Also Copy To"),
                 })
        {
            await dialog.InvokeAsync(() => sections.OpenAsync(page));

            await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-tab-page").TextContent.Should().Contain(text));
            dialog.Find(".settings-page-name").TextContent.Should().Be(page.Name);
            dialog.FindAll(".screen-error").Should().BeEmpty();
        }
    }
}
