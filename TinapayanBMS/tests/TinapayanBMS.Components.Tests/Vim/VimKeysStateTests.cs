using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.Vim;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Components.Tests.Fixtures;
using TinapayanBMS.Components.Vim;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Components.Tests.Vim;

/// <summary>
/// VimKeysState.Run: what's typed after the colon, run on the screen on show. The screens of records it runs on are
/// stood in for by <see cref="TestRecordScreen"/>, as RMS's tests use its Products screen. As TinapayanRMS's.
/// </summary>
public class VimKeysStateTests
{
    [Test]
    [Arguments("pre", "prepare")]
    [Arguments("pl", "plan")]
    [Arguments("pa", "packs")]
    [Arguments("mi", "mixes")]
    [Arguments("gr", "groups")]
    [Arguments("set", "settings")]
    public async Task A_screens_command_gives_its_address(string line, string url)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run(line).Should().Be(new VimCommandResult(Url: url));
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
    [Arguments("print", "There is nothing to print on this screen.")]
    public async Task A_record_command_needs_a_screen_of_records(string line, string message)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        // Settings' Recipe API tab has no records to save or open, and nothing to print: it's on show, and the commands say so.
        keys.Show(context.Services.GetRequiredService<RecipeApiState>());

        keys.Run(line).Message.Should().Be(message);
    }

    [Test]
    public async Task A_record_command_runs_on_the_screen_on_show()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var screen = new TestRecordScreen();
        keys.Show(screen);

        // Nothing is open and nothing has been typed: Save and Delete have nothing to act on, and no name matches.
        keys.Run("w").Message.Should().Be("There is nothing to save.");
        keys.Run("delete").Message.Should().Be("There is nothing to delete.");
        keys.Run("e pandesal").Message.Should().Be("Nothing on this screen is named “pandesal”.");

        screen.CanSave = true;
        keys.Run("w").Should().Be(new VimCommandResult());
        keys.Run("e ube").Should().Be(new VimCommandResult());

        screen.Saved.Should().Be(1, ":w runs the screen's own Save, as its button does");
        screen.Opened.Should().Equal("ube");
    }

    [Test]
    public async Task Print_runs_the_screens_own_Print()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var screen = new TestRecordScreen();
        keys.Show(screen);

        keys.Run("print").Message.Should().Be("There is nothing to print yet.");

        screen.CanPrint = true;
        keys.Run("print").Should().Be(new VimCommandResult());
        screen.Printed.Should().Be(1);
    }

    [Test]
    public async Task Sync_runs_the_title_bars_Sync()
    {
        var rms = new FakeRmsRecipeSource { Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS at http://office-pc:5290.") };
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton<IRmsRecipeSource>(rms);
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var finished = new TaskCompletionSource<SyncFinished>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Services.GetRequiredService<SyncState>().Finished += done => finished.TrySetResult(done);

        keys.Run("sync").Should().Be(new VimCommandResult());

        (await finished.Task.WaitAsync(TimeSpan.FromSeconds(15))).Message
            .Should().Be("Could not sync from TinapayanRMS: Could not reach TinapayanRMS at http://office-pc:5290.");
    }

    [Test]
    public async Task A_screen_that_has_gone_is_no_longer_the_one_on_show()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var mixes = new TestRecordScreen();
        var groups = new TestRecordScreen();

        // Going from one screen to another: the new screen shows before the old one is taken down.
        keys.Show(mixes);
        keys.Show(groups);
        keys.Hide(mixes);

        keys.Screen.Should().BeSameAs(groups);

        keys.Hide(groups);
        keys.Screen.Should().BeNull();
    }

    [Test]
    public async Task A_screen_shown_over_another_gives_the_keys_back_as_it_goes()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var plan = new TestRecordScreen();
        var dialog = new TestRecordScreen();

        // A dialog's state over the screen's: :w is the screen's again once the dialog closes.
        keys.Show(plan);
        keys.Show(dialog);
        keys.Screen.Should().BeSameAs(dialog);

        keys.Hide(dialog);
        keys.Screen.Should().BeSameAs(plan);
    }

    /// <summary>A screen of records with something to print, as Plan is: counts what its commands were asked to do.</summary>
    private sealed class TestRecordScreen : IRecordScreen, IPrintScreen
    {
        public TestRecordScreen()
        {
            NewCommand = ScreenCommand.Of(() => { }, () => false);
            SaveCommand = ScreenCommand.Of(() => Saved++, () => CanSave);
            DeleteCommand = ScreenCommand.Of(() => { }, () => false);
            PrintCommand = ScreenCommand.Of(() => Printed++, () => CanPrint);
        }

        public bool CanSave { get; set; }

        public bool CanPrint { get; set; }

        public int Saved { get; private set; }

        public int Printed { get; private set; }

        public List<string> Opened { get; } = [];

        public ScreenCommand NewCommand { get; }

        public ScreenCommand SaveCommand { get; }

        public ScreenCommand DeleteCommand { get; }

        public ScreenCommand PrintCommand { get; }

        public bool OpenByName(string text)
        {
            if (text != "ube")
            {
                return false;
            }

            Opened.Add(text);
            return true;
        }
    }
}
