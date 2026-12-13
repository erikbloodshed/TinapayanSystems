using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Recipe API tab: it shows what's saved, and Save and Test saves what's typed, asks RMS whether it answers,
/// then syncs from it. The WPF app's SettingsViewModelTests, ported.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RecipeApiStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private readonly InMemoryViewStateStore _viewState = new();
    private readonly FakeRmsRecipeSource _rms = new();
    private SyncState? _sync;

    private RecipeApiState CreateState()
    {
        new RmsSettings("http://office-pc:5290", "s3cret").WriteTo(_viewState);
        var logger = new LoggerConfiguration().CreateLogger();
        var factory = CreateDbContextFactory();
        var copy = new RecipeCopyRepository(factory);
        var clock = new TestClock(new DateTime(2026, 10, 31, 7, 42, 0));
        var orders = new SmsOrderImport(new FakeSmsOrderSource(), new ProductionOrderRepository(factory), new StoreRepository(factory), _viewState);
        _sync = new SyncState(new RmsSync(_rms, copy, clock), orders, copy, clock, logger);
        return new RecipeApiState(_viewState, _rms, _sync, logger);
    }

    [Test]
    public Task Opening_shows_the_saved_address_and_key() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();

        await state.LoadCommand.ExecuteAsync();

        (state.Address, state.Key).Should().Be(("http://office-pc:5290", "s3cret"));
    });

    [Test]
    public Task Save_and_Test_saves_what_was_typed_says_RMS_answered_and_syncs_from_it() => UiThread.RunAsync(async () =>
    {
        _rms.Mixes[10] = new(new(10, "Sweet Dough", 1, "Dough", 1, 1000m, null), []);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.Address = "  http://192.168.1.20:5290 ";
        state.Key = "  ";

        await state.SaveAndTestCommand.ExecuteAsync();

        RmsSettings.ReadFrom(_viewState).Should().Be(new RmsSettings("http://192.168.1.20:5290", null));
        state.Address.Should().Be("http://192.168.1.20:5290");
        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Saved. TinapayanRMS answered at http://192.168.1.20:5290 (Recipe API version 1).");
        await Settle.UntilAsync(state, () => _sync!.Last is { MixCount: 1 }, () => _sync!.SyncedText);
    });

    [Test]
    public Task An_empty_address_saves_this_PCs_own() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.Address = "";

        await state.SaveAndTestCommand.ExecuteAsync();

        RmsSettings.ReadFrom(_viewState).Address.Should().Be(RmsSettings.DefaultAddress);
        await state.WhenIdleAsync();
    });

    [Test]
    public Task When_RMS_doesnt_answer_the_settings_are_still_saved_and_the_error_says_so() => UiThread.RunAsync(async () =>
    {
        _rms.Unavailable = new RmsUnavailableException("Couldn't reach TinapayanRMS at http://nowhere:5290.");
        var state = CreateState();
        state.Address = "http://nowhere:5290";

        await state.SaveAndTestCommand.ExecuteAsync();

        RmsSettings.ReadFrom(_viewState).Address.Should().Be("http://nowhere:5290");
        state.SuccessMessage.Should().BeNull();
        state.ErrorMessage.Should().Be("Saved. Couldn't reach TinapayanRMS at http://nowhere:5290.");
        await state.WhenIdleAsync();
    });
}
