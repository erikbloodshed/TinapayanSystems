using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Vim;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Reports;
using Tinapayan.Shared.Components.Settings;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Printing;
using TinapayanRMS.Components.Shared;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Components.Vim;

namespace TinapayanRMS.Components.Tests.Vim;

/// <summary>VimKeysState.Run: what's typed after the colon, run on the screen on show.</summary>
public class VimKeysStateTests
{
    [Test]
    [Arguments("raw", "raw-materials")]
    [Arguments("sub", "sub-recipes")]
    [Arguments("pro", "products")]
    [Arguments("rep", "reports/product-costs")]
    [Arguments("si", "price-simulator")]
    public async Task A_screens_command_opens_it(string line, string url)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run(line).Should().Be(new VimCommandResult());

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/" + url);
    }

    [Test]
    public async Task Settings_opens_its_dialog_over_the_screen()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run("set").Should().Be(new VimCommandResult());

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Company);
    }

    // The record under Settings can't be seen: a :w or :delete there would act on it unseen.
    [Test]
    [Arguments("w", "There is nothing to save on this screen.")]
    [Arguments("delete", "There is nothing to delete on this screen.")]
    [Arguments("e pandesal", "There is no list to open from on this screen.")]
    [Arguments("revert", "Revert is not on this screen.")]
    public async Task While_Settings_is_open_a_record_command_doesnt_reach_the_screen_under_it(string line, string message)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        keys.Show(context.Services.GetRequiredService<ProductsState>());

        context.Services.GetRequiredService<SettingsSections>().Open();

        keys.Run(line).Message.Should().Be(message);
    }

    // Closing one to open the other would have Syncfusion put the cursor back where the first found it.
    [Test]
    public async Task Print_and_Settings_dont_open_over_each_other()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var settings = context.Services.GetRequiredService<SettingsSections>();
        var print = context.Services.GetRequiredService<PrintPreviews>();
        _ = context.Services.GetRequiredService<ScreenLinks>();

        settings.Open();
        keys.Run("print").Message.Should().Be("Close Settings first.");
        print.Showing.Should().BeNull();

        settings.Close();
        keys.Run("print");
        keys.Run("settings").Message.Should().Be("Close Print first.");
        settings.Showing.Should().BeNull();
    }

    [Test]
    public async Task Help_asks_for_the_cheat_sheet()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run(":help").Should().Be(new VimCommandResult(Help: true));
    }

    [Test]
    public async Task What_cant_be_read_is_said()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run("bogus").Message.Should().Be("Not a command: bogus. :help lists them all.");
    }

    [Test]
    [Arguments("w", "There is nothing to save on this screen.")]
    [Arguments("new", "There is nothing to start here.")]
    [Arguments("delete", "There is nothing to delete on this screen.")]
    [Arguments("e pandesal", "There is no list to open from on this screen.")]
    [Arguments("revert", "Revert is not on this screen.")]
    public async Task A_record_command_needs_a_screen_of_records(string line, string message)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        // Reports has no records to save or open: it's on show, and the commands say so.
        keys.Show(context.Services.GetRequiredService<ReportsState>());

        keys.Run(line).Message.Should().Be(message);
    }

    [Test]
    public async Task A_record_command_runs_on_the_screen_on_show()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var products = context.Services.GetRequiredService<ProductsState>();
        keys.Show(products);

        // Nothing is open and nothing has been typed: Save and Delete have nothing to act on, and no name matches.
        keys.Run("w").Message.Should().Be("There is nothing to save.");
        keys.Run("delete").Message.Should().Be("There is nothing to delete.");
        keys.Run("e pandesal").Message.Should().Be("Nothing on this screen is named “pandesal”.");
    }

    [Test]
    public async Task A_screen_that_has_gone_is_no_longer_the_one_on_show()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var products = context.Services.GetRequiredService<ProductsState>();
        var reports = context.Services.GetRequiredService<ReportsState>();

        // Going from Products to Reports: the new screen shows before the old one is taken down.
        keys.Show(products);
        keys.Show(reports);
        keys.Hide(products);

        keys.Screen.Should().BeSameAs(reports);

        keys.Hide(reports);
        keys.Screen.Should().BeNull();
    }

    [Test]
    public async Task A_screen_shown_over_another_gives_the_keys_back_as_it_goes()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var products = context.Services.GetRequiredService<ProductsState>();
        var print = context.Services.GetRequiredService<PrintDialogState>();

        // The Print dialog's products over Products: :w is Products' again once the dialog closes.
        keys.Show(products);
        keys.Show(print);
        keys.Screen.Should().BeSameAs(print);

        keys.Hide(print);
        keys.Screen.Should().BeSameAs(products);
    }

    [Test]
    public async Task Print_opens_the_Print_dialog_on_what_Products_has_open()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var dialog = context.Services.GetRequiredService<PrintPreviews>();

        // As the layout starts it, so Products' Print reaches the dialog.
        _ = context.Services.GetRequiredService<ScreenLinks>();

        keys.Run("print").Should().Be(new VimCommandResult());

        dialog.Showing.Should().Be(PrintPreviewKind.Products);
    }
}
