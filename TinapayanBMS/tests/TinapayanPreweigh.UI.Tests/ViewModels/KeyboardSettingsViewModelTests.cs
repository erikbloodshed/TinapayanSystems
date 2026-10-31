using AwesomeAssertions;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>KeyboardSettingsViewModel: the Vim keys' box on Settings' Keyboard card, kept for the Windows user.</summary>
public class KeyboardSettingsViewModelTests
{
    [Fact]
    public void The_keys_start_off_for_a_user_who_never_turned_them_on()
    {
        new KeyboardSettingsViewModel(new InMemorySettingsStore(), _ => { }).IsVimKeysOn.Should().BeFalse();
    }

    [Fact]
    public void Ticking_the_box_keeps_the_choice_and_turns_the_keys_on_in_the_running_app()
    {
        var store = new InMemorySettingsStore();
        var applied = new List<bool>();
        var viewModel = new KeyboardSettingsViewModel(store, applied.Add);

        viewModel.IsVimKeysOn = true;

        applied.Should().Equal(true);
        store.VimKeys.Should().BeTrue();
        new KeyboardSettingsViewModel(store, _ => { }).IsVimKeysOn.Should().BeTrue("the next run starts with them on");

        viewModel.IsVimKeysOn = false;

        applied.Should().Equal(true, false);
        store.VimKeys.Should().BeFalse();
    }

    [Fact]
    public void Setting_the_box_to_what_it_already_is_changes_nothing()
    {
        var store = new InMemorySettingsStore();
        var applied = new List<bool>();
        var viewModel = new KeyboardSettingsViewModel(store, applied.Add);

        viewModel.IsVimKeysOn = false;

        applied.Should().BeEmpty();
    }
}
