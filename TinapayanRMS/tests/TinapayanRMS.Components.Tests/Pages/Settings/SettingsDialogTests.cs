using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Shared;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Components.Vim;
using TinapayanRMS.Presentation.Shared;
using CostingDefaults = TinapayanRMS.Domain.Entities.CostingDefaults;

namespace TinapayanRMS.Components.Tests.Pages.Settings;

/// <summary>
/// The Settings dialog (SettingsDialog over SettingsSections): its tabs down the left, the one picked beside them; its ✕ or a
/// move to another address closes it, unless a tab is at work; and the screens under it are told once its tab has gone.
/// </summary>
public class SettingsDialogTests
{
    private static BunitContext NewContext(IBusyWork? busy = null)
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<ICostingDefaultsRepository>(new InMemoryCostingDefaults());
        context.Services.AddSingleton<UseCases.Database.IBackupLibrary>(new EmptyBackups());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        if (busy is not null)
        {
            context.Services.AddScoped(_ => busy);
        }

        return context.RenderingAsTheWebView();
    }

    [Test]
    public async Task It_lists_the_tabs_down_the_left_and_shows_the_one_picked()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();

        await dialog.InvokeAsync(() => sections.Open(SettingsSection.Keyboard));

        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-dialog .settings-tab.active").TextContent.Should().Be("Keyboard"));
        dialog.FindAll(".settings-tab").Select(tab => tab.TextContent).Should().Equal(
            "Units of Measure", "Material Categories", "Suppliers", "Product Categories", "Product Tags", "Roles", "Kits", "Costing Defaults", "Optional Fields",
            "Printing", "Keyboard", "Security", "Databases", "Backups");
        dialog.Find(".settings-tab-page").TextContent.Should().Contain("Vim keys");

        await dialog.FindAll(".settings-tab").Single(tab => tab.TextContent == "Optional Fields").ClickAsync(new MouseEventArgs());

        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-tab-page").TextContent.Should().Contain("Allergens"));
        sections.Showing.Should().Be(SettingsSection.OptionalFields);
    }

    [Test]
    public async Task Its_close_button_closes_it_and_draws_no_tab()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();
        await dialog.InvokeAsync(() => sections.Open(SettingsSection.Keyboard));
        await dialog.WaitForAssertionAsync(() => dialog.FindAll(".settings-tab-page").Should().ContainSingle());

        await dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());

        await dialog.WaitForAssertionAsync(() => sections.Showing.Should().BeNull());
        await dialog.WaitForAssertionAsync(() => dialog.FindAll(".settings-tab-page").Should().BeEmpty());
    }

    // As with the Print dialog: the activity bar, Find, Back and Forward all go to another address.
    [Test]
    public async Task A_move_to_another_address_closes_it_and_the_screens_are_told_once_its_tab_has_gone()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var vimKeys = context.Services.GetRequiredService<VimKeysState>();
        var dialog = context.Render<SettingsDialog>();
        object? onShowWhenTold = new();
        using var follow = sections.OnClosed(() =>
        {
            onShowWhenTold = vimKeys.Screen;
            return Task.CompletedTask;
        });
        await dialog.InvokeAsync(() => sections.Open(SettingsSection.OptionalFields));
        await dialog.WaitForAssertionAsync(() => vimKeys.Screen.Should().NotBeNull("the tab is a screen, shown as it's drawn"));

        await dialog.InvokeAsync(() => context.Services.GetRequiredService<NavigationManager>().NavigateTo("reports"));

        await dialog.WaitForAssertionAsync(() => onShowWhenTold.Should().BeNull("the tab had gone by then, so its reads can't land in it"));
        sections.Showing.Should().BeNull();
    }

    // What a tab at work asks next (Open it now?) needs its tab there to answer it.
    [Test]
    public async Task While_a_tab_is_at_work_neither_its_close_button_nor_a_move_closes_it()
    {
        var busy = new Busy();
        await using var context = NewContext(busy);
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();
        await dialog.InvokeAsync(() => sections.Open(SettingsSection.Keyboard));
        await dialog.WaitForAssertionAsync(() => dialog.FindAll(".settings-tab-page").Should().ContainSingle());

        await dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await dialog.InvokeAsync(() => context.Services.GetRequiredService<NavigationManager>().NavigateTo("reports"));

        sections.Showing.Should().Be(SettingsSection.Keyboard);

        busy.KeepsWindowOpen = null;
        await dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await dialog.WaitForAssertionAsync(() => sections.Showing.Should().BeNull());
    }

    [Test]
    public async Task A_tab_shown_and_closed_is_let_go()
    {
        await using var context = NewContext();
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();

        var shown = await ShowKeyboardAsync(dialog, sections);
        await dialog.InvokeAsync(() => sections.Close());
        await dialog.WaitForAssertionAsync(() => dialog.FindAll(".settings-tab-page").Should().BeEmpty());
        dialog.Render();

        shown.IsCollected().Should().BeTrue("the tab lives only while it's shown; its state is the page's");
    }

    // Kept out of the test, so nothing of the test's holds the tab.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> ShowKeyboardAsync(IRenderedComponent<SettingsDialog> dialog, SettingsSections sections)
    {
        await dialog.InvokeAsync(() => sections.Open(SettingsSection.Keyboard));
        await dialog.WaitForAssertionAsync(() => dialog.FindComponents<Keyboard>().Should().ContainSingle());
        return new WeakReference(dialog.FindComponent<Keyboard>().Instance);
    }

    private sealed class Busy : IBusyWork
    {
        public string? KeepsWindowOpen { get; set; } = "Settings → Backups is still at work (Backing up).";
    }

    private sealed class InMemoryCostingDefaults : ICostingDefaultsRepository
    {
        private readonly CostingDefaults _defaults = new();

        public Task<CostingDefaults> GetAsync(CancellationToken cancellationToken) => Task.FromResult(_defaults);

        public Task SetAsync(CostingDefaults value, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetOptionalFieldsAsync(bool showAllergens, bool showTolerance, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
