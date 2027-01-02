using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Tests.Fixtures;
using CostingDefaults = TinapayanRMS.Domain.Entities.CostingDefaults;

namespace TinapayanRMS.Components.Tests.Pages.Settings;

/// <summary>The app's own pages (SettingsPages) in the Settings dialog, whose ways are the shared tests' (Shared/tests).</summary>
public class SettingsDialogTests
{
    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<ICostingDefaultsRepository>(new InMemoryCostingDefaults());
        context.Services.AddSingleton<UseCases.Database.IBackupLibrary>(new EmptyBackups());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        return context.RenderingAsTheWebView();
    }

    [Test]
    public async Task It_lists_the_entries_and_opens_on_Company()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();

        await dialog.InvokeAsync(() => sections.Open());

        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-tab.active").TextContent.Should().Be("Company"));
        dialog.FindAll(".settings-tab").Select(line => line.TextContent).Should().Equal(
            "Company", "Costing", "Lists", "Keyboard", "TinapayanMMS", "Password and Lock", "Data", "About");
        sections.Entries.Where(entry => entry.HasTabs).Select(entry => string.Join(", ", entry.Pages.Select(page => page.TabName))).Should().Equal(
            "Details, Printing",
            "Rates, Monthly Costs",
            "Material Categories, Product Categories, Product Tags, Recipe Roles, Units of Measure",
            "Backups, Databases, Reset Database");
        sections.Pages.Where(page => page.ClearsData).Should().Equal(SettingsPages.StartOver);
    }

    [Test]
    public async Task The_pages_drawn_with_no_database_each_draw_under_their_own_heading()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();

        foreach (var (page, text) in new (SettingsPage, string)[]
                 {
                     (SettingsPages.Company, "Company Details"),
                     (SettingsPages.Costing, "Every Product's Price"),
                     (SettingsPages.Printing, "On Each Printout"),
                     (SettingsPages.Keyboard, "Vim keys"),
                     (SettingsPages.Mms, "Address"),
                     (SettingsPages.Backups, "Also Copy To"),
                     (SettingsPages.Databases, "Open Now"),
                     (SettingsPages.StartOver, "Empty the Database"),
                 })
        {
            await dialog.InvokeAsync(() => sections.OpenAsync(page));

            await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-tab-page").TextContent.Should().Contain(text));
            dialog.Find(".settings-page-name").TextContent.Should().Be(sections.Entries.Single(entry => entry.Pages.Contains(page)).Name);
            dialog.FindAll(".screen-error").Should().BeEmpty();
        }
    }

    [Test]
    public async Task A_rate_changed_is_asked_about_before_Costing_is_left_and_No_puts_it_back()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();
        var questions = context.Render<Tinapayan.Shared.Components.Controls.ConfirmationHost>();
        await dialog.InvokeAsync(() => sections.OpenAsync(SettingsPages.Costing));
        await dialog.WaitForAssertionAsync(() => dialog.Find("#labor-percent").GetAttribute("value").Should().Be("0.00"));

        await dialog.Find("#labor-percent").InputAsync("25");
        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-save-state").TextContent.Should().Be("Unsaved changes"));
        var picking = dialog.FindAll(".settings-tab").Single(tab => tab.TextContent == "Company").ClickAsync(new MouseEventArgs());

        await questions.WaitForAssertionAsync(() => questions.Markup.Should().Contain("Save changes to Costing?"));
        sections.Showing.Should().Be(SettingsPages.Costing);

        await questions.FindAll("button").Single(button => button.TextContent.Trim() == "No").ClickAsync(new MouseEventArgs());
        await picking;
        await dialog.WaitForAssertionAsync(() => sections.Showing.Should().Be(SettingsPages.Company));
        context.Services.GetRequiredService<Presentation.Settings.CostingDefaultsState>().EditingLaborPercent.Should().Be(0m);
    }

    private sealed class InMemoryCostingDefaults : ICostingDefaultsRepository
    {
        private readonly CostingDefaults _defaults = new();

        public Task<CostingDefaults> GetAsync(CancellationToken cancellationToken) => Task.FromResult(_defaults);

        public Task SetAsync(CostingDefaults value, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
