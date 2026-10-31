using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>The Settings dialog: it shows what's saved, and Save and Test saves what's typed and asks RMS whether it answers.</summary>
public class SettingsViewModelTests
{
    private readonly InMemorySettingsStore _settings = new(new RmsSettings("http://office-pc:5290", "s3cret"));
    private readonly FakeRmsRecipeSource _rms = new();

    private SettingsViewModel CreateViewModel()
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        return new SettingsViewModel(_settings, _rms, new LoggerConfiguration().CreateLogger());
    }

    [Fact]
    public async Task Opening_shows_the_saved_address_and_key()
    {
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        (viewModel.Address, viewModel.Key).Should().Be(("http://office-pc:5290", "s3cret"));
    }

    [Fact]
    public async Task Save_and_Test_saves_what_was_typed_and_says_RMS_answered()
    {
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        viewModel.Address = "  http://192.168.1.20:5290 ";
        viewModel.Key = "  ";

        await viewModel.SaveAndTestCommand.Execute();

        _settings.Rms.Should().Be(new RmsSettings("http://192.168.1.20:5290", null));
        viewModel.Address.Should().Be("http://192.168.1.20:5290");
        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Saved. TinapayanRMS answered at http://192.168.1.20:5290 (Recipe API version 1).");
    }

    [Fact]
    public async Task An_empty_address_saves_this_PCs_own()
    {
        var viewModel = CreateViewModel();
        viewModel.Address = "";

        await viewModel.SaveAndTestCommand.Execute();

        _settings.Rms.Address.Should().Be(RmsSettings.DefaultAddress);
    }

    [Fact]
    public async Task When_RMS_doesnt_answer_the_settings_are_still_saved_and_the_error_says_so()
    {
        _rms.Unavailable = new RmsUnavailableException("Couldn't reach TinapayanRMS at http://nowhere:5290.");
        var viewModel = CreateViewModel();
        viewModel.Address = "http://nowhere:5290";

        await viewModel.SaveAndTestCommand.Execute();

        _settings.Rms.Address.Should().Be("http://nowhere:5290");
        viewModel.SuccessMessage.Should().BeNull();
        viewModel.ErrorMessage.Should().Be("Saved. Couldn't reach TinapayanRMS at http://nowhere:5290.");
    }
}
