using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Layout;
using Tinapayan.Shared.Components.Settings;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Tests.Fixtures;

namespace TinapayanRMS.Components.Tests.Layout;

/// <summary>
/// The window's banners about the backups: the reminder to set Also Copy To while every backup is on this computer only,
/// which closes until the app starts again, and the warning while the newest backup wouldn't restore when it was proved.
/// </summary>
public class BackupBannerTests
{
    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IAccessSettingsRepository>(new InMemoryAccessSettings());
        context.Services.AddSingleton<IDatabaseUpdater>(new StubDatabaseUpdater());
        // Choose a Folder draws Settings → Backups, which would list the PC's own backups folder.
        context.Services.AddSingleton<UseCases.Database.IBackupLibrary>(new EmptyBackups());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        return context.RenderingAsTheWebView();
    }

    [Test]
    public async Task With_no_second_folder_a_reminder_shows_and_closed_it_stays_closed_on_a_page_loaded_afresh()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<AppLock>().Unlock();

        var layout = context.Render<MainLayout>();
        layout.Find("#copy-folder-banner").TextContent.Should().Contain("on this computer only");

        await layout.Find("#copy-folder-banner .app-banner-close").ClickAsync(new MouseEventArgs());

        await layout.WaitForAssertionAsync(() => layout.FindAll("#copy-folder-banner").Should().BeEmpty());

        // The page loaded afresh, as after a restore: the old layout goes before the new one is drawn.
        await context.DisposeComponentsAsync();
        context.Render<MainLayout>().FindAll("#copy-folder-banner").Should().BeEmpty("it stays closed until the application starts again");
    }

    [Test]
    public async Task Setting_a_second_folder_takes_the_reminder_away_and_clearing_it_brings_it_back()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<AppLock>().Unlock();
        var backups = context.Services.GetRequiredService<AutomaticBackups>();
        var layout = context.Render<MainLayout>();

        backups.CopyFolder = @"E:\Backups";
        await layout.WaitForAssertionAsync(() => layout.FindAll("#copy-folder-banner").Should().BeEmpty());

        backups.CopyFolder = null;
        await layout.WaitForAssertionAsync(() => layout.FindAll("#copy-folder-banner").Should().ContainSingle());
    }

    [Test]
    public async Task Choose_a_Folder_opens_Settings_on_its_Backups_page()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<AppLock>().Unlock();
        var layout = context.Render<MainLayout>();

        await layout.Find("#copy-folder-banner button:not(.app-banner-close)").ClickAsync(new MouseEventArgs());

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Backups);
        await layout.WaitForAssertionAsync(() => layout.Find(".settings-tab-page").TextContent.Should().Contain("Also Copy To"));
        layout.Find("main.app-page").HasAttribute("inert").Should().BeTrue("the screen under it is out of reach, of the keys too");
    }

    [Test]
    public async Task A_backup_that_wouldnt_restore_is_said_over_every_screen_until_one_does()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<AppLock>().Unlock();
        var status = context.Services.GetRequiredService<AppStatus>();
        var layout = context.Render<MainLayout>();
        layout.FindAll("#backup-proof-banner").Should().BeEmpty();

        status.WarnOfBackupProof("The backup of November 25 at 9:00 AM could not be restored when it was checked on November 25.");
        await layout.WaitForAssertionAsync(() => layout.Find("#backup-proof-banner").TextContent.Should().Contain("could not be restored"));

        status.WarnOfBackupProof(null);
        await layout.WaitForAssertionAsync(() => layout.FindAll("#backup-proof-banner").Should().BeEmpty());
    }

    [Test]
    public async Task Locked_the_window_shows_neither_banner()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<AppStatus>().WarnOfBackupProof("It could not be restored.");

        var layout = context.Render<MainLayout>();

        layout.FindAll("#copy-folder-banner, #backup-proof-banner").Should().BeEmpty("the sign-in panel shows nothing of the application's data");
    }
}
