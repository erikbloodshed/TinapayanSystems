using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Settings;

/// <summary>Settings' MMS Server tab: what's typed saved and tried, a certificate accepted once, and the link turned off.</summary>
public class MmsServerStateTests
{
    private readonly InMemoryViewStateStore _viewState = new();
    private readonly FakeWarehouse _warehouse = new();

    private MmsServerState CreateState() => new(_viewState, _warehouse, new LoggerConfiguration().CreateLogger());

    [Test]
    public Task Save_and_Test_saves_what_was_typed_and_says_who_answered() => UiThread.RunAsync(async () =>
    {
        new MmsSettings("https://office-pc:5292", "old", "AB:CD").WriteTo(_viewState);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        (state.Address, state.Key).Should().Be(("https://office-pc:5292", "old"));

        state.Key = " new ";
        await state.SaveAndTestCommand.ExecuteAsync();

        MmsSettings.ReadFrom(_viewState).Should().Be(new MmsSettings("https://office-pc:5292", "new", "AB:CD"), "the same server's certificate is still accepted");
        state.SuccessMessage.Should().Contain("TinapayanMMS 1.0.99 answered").And.Contain("for Production");
    });

    [Test]
    public Task A_certificate_not_met_before_is_shown_and_kept_once_accepted() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.Address = "https://office-pc:5292";
        _warehouse.Trouble = new UntrustedMmsException("12:34", changed: false);

        await state.SaveAndTestCommand.ExecuteAsync();
        (state.Shown?.Fingerprint, state.ErrorMessage, state.SuccessMessage).Should().Be(("12:34", null, null));

        _warehouse.Trouble = null;
        await state.TrustCommand.ExecuteAsync();
        MmsSettings.ReadFrom(_viewState).Fingerprint.Should().Be("12:34");
        state.Shown.Should().BeNull();
        state.SuccessMessage.Should().Contain("answered");
    });

    [Test]
    public Task Another_address_forgets_the_certificate_and_none_turns_the_link_off() => UiThread.RunAsync(async () =>
    {
        new MmsSettings("https://office-pc:5292", "key", "AB:CD").WriteTo(_viewState);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();

        state.Address = "https://new-pc:5292";
        await state.SaveAndTestCommand.ExecuteAsync();
        MmsSettings.ReadFrom(_viewState).Fingerprint.Should().BeNull();

        state.Address = " ";
        await state.SaveAndTestCommand.ExecuteAsync();
        MmsSettings.ReadFrom(_viewState).IsOn.Should().BeFalse();
        state.SuccessMessage.Should().Contain("isn't connected");
    });

    [Test]
    public Task One_that_doesn_t_answer_is_said_with_what_was_typed_saved() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.Address = "https://office-pc:5292";
        _warehouse.Trouble = new MmsUnavailableException("Couldn't reach MMS Server.");

        await state.SaveAndTestCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("Saved. Couldn't reach MMS Server.");
        MmsSettings.ReadFrom(_viewState).Address.Should().Be("https://office-pc:5292");
    });
}
