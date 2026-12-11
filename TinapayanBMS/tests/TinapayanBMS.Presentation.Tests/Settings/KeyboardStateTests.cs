using AwesomeAssertions;
using TinapayanBMS.Infrastructure.Services;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Settings;

/// <summary>KeyboardState: the Vim keys' box on Settings' Keyboard tab, kept for the Windows user.</summary>
public class KeyboardStateTests
{
    [Test]
    public void The_keys_start_off_for_a_user_who_never_turned_them_on()
    {
        var store = new InMemoryViewStateStore();

        new KeyboardState(store, _ => { }).IsVimKeysOn.Should().BeFalse();
        KeyboardState.IsVimKeysSaved(store).Should().BeFalse();
    }

    [Test]
    public void Ticking_the_box_keeps_the_choice_and_turns_the_keys_on_in_the_running_app()
    {
        var store = new InMemoryViewStateStore();
        var applied = new List<bool>();
        var state = new KeyboardState(store, applied.Add);

        state.IsVimKeysOn = true;

        applied.Should().Equal(true);
        KeyboardState.IsVimKeysSaved(store).Should().BeTrue();
        new KeyboardState(store, _ => { }).IsVimKeysOn.Should().BeTrue("the next run starts with them on");

        state.IsVimKeysOn = false;

        applied.Should().Equal(true, false);
        KeyboardState.IsVimKeysSaved(store).Should().BeFalse();
    }

    [Test]
    public void Setting_the_box_to_what_it_already_is_writes_nothing()
    {
        var store = new InMemoryViewStateStore(new Dictionary<string, IReadOnlyList<string>> { [KeyboardState.VimKeysKey] = ["on"] });
        var applied = new List<bool>();
        var state = new KeyboardState(store, applied.Add);

        state.IsVimKeysOn = true;

        store.WriteCount.Should().Be(0);
        applied.Should().BeEmpty();
    }

    [Test]
    public async Task The_WPF_apps_choice_comes_over_where_the_box_reads_it()
    {
        var folder = Directory.CreateTempSubdirectory("tinapayanbms-seed-");
        try
        {
            var legacyFile = Path.Combine(folder.FullName, "settings.json");
            await File.WriteAllTextAsync(legacyFile, """{ "vimKeys": true }""");
            var store = new InMemoryViewStateStore();

            ViewStateSeed.Seed(store, legacyFile);

            KeyboardState.IsVimKeysSaved(store).Should().BeTrue("ViewStateSeed writes the choice under the key KeyboardState reads");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
