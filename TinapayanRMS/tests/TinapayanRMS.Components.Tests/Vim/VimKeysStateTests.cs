using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Reports;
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
    [Arguments("bat", "batches")]
    [Arguments("rep", "reports")]
    [Arguments("si", "price-simulator")]
    public async Task A_screens_command_gives_its_address(string line, string url)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run(line).Should().Be(new VimCommandResult(Url: url));
    }

    [Test]
    public async Task Settings_opens_its_dialog_over_the_screen()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run("set").Should().Be(new VimCommandResult());

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsSection.UnitsOfMeasure);
    }

    // The record under Settings can't be seen: a :w or :delete there would act on it unseen.
    [Test]
    [Arguments("w", "There's nothing to save on this screen.")]
    [Arguments("delete", "There's nothing to delete on this screen.")]
    [Arguments("e pandesal", "There's no list to open from on this screen.")]
    [Arguments("revert", "Revert isn't on this screen.")]
    [Arguments("move dry", "There's nothing to move on this screen.")]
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
    [Arguments("w", "There's nothing to save on this screen.")]
    [Arguments("new", "There's nothing to start here.")]
    [Arguments("delete", "There's nothing to delete on this screen.")]
    [Arguments("e pandesal", "There's no list to open from on this screen.")]
    [Arguments("revert", "Revert isn't on this screen.")]
    [Arguments("move dry", "There's nothing to move on this screen.")]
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
        keys.Run("w").Message.Should().Be("There's nothing to save.");
        keys.Run("delete").Message.Should().Be("There's nothing to delete.");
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

    [Test]
    public async Task Move_picks_the_kit_then_moves_the_ticked_lines_as_its_button_does()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var batches = new KitMoveScreen();
        keys.Show(batches);

        keys.Run("move").Message.Should().Be("Say which one: :move kit");
        keys.Run("mo dry").Message.Should().Be("Tick the lines to move first.");
        batches.Picked.Should().BeEmpty("nothing is ticked, so no kit was picked");

        batches.Ticked = true;
        keys.Run("mo xyz").Message.Should().Be("No kit xyz.");
        batches.Moves.Should().Be(0);

        keys.Run("move dry").Should().Be(new VimCommandResult());

        batches.Picked.Should().Equal("xyz", "dry");
        batches.Moves.Should().Be(1);
    }

    /// <summary>A screen that moves ticked lines (Batches), as the keys reach it: what it was asked to pick, and how often it moved.</summary>
    private sealed class KitMoveScreen : TinapayanRMS.Presentation.Shared.IKitMoveScreen
    {
        public KitMoveScreen() => MoveCommand = new TinapayanRMS.Presentation.Shared.ScreenCommand(() => { Moves++; return Task.CompletedTask; }, () => Ticked);

        public bool Ticked { get; set; }

        public int Moves { get; private set; }

        public List<string> Picked { get; } = [];

        public TinapayanRMS.Presentation.Shared.ScreenCommand MoveCommand { get; }

        public string? PickMoveTarget(string name)
        {
            Picked.Add(name);
            return name == "dry" ? null : $"No kit {name}.";
        }
    }
}