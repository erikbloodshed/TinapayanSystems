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
/// Settings' Sales Order API tab: it shows what's saved; Save and Test saves what's typed, asks TinapayanSMS whether it
/// answers, then takes its orders; and an empty address turns the link off.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SalesOrderApiStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private readonly InMemoryViewStateStore _viewState = new();
    private readonly FakeSmsOrderSource _sms = new();

    private SalesOrderApiState CreateState()
    {
        var logger = new LoggerConfiguration().CreateLogger();
        var factory = CreateDbContextFactory();
        var copy = new RecipeCopyRepository(factory);
        var clock = new TestClock(new DateTime(2026, 12, 7, 9, 0, 0));
        var orders = new SmsOrderImport(_sms, new ProductionOrderRepository(factory), new StoreRepository(factory), _viewState);
        var sync = new SyncState(new RmsSync(new FakeRmsRecipeSource(), copy, clock), orders, copy, clock, logger);
        return new SalesOrderApiState(_viewState, _sms, sync, logger);
    }

    [Test]
    public Task Opening_shows_the_saved_address_and_key() => UiThread.RunAsync(async () =>
    {
        new SmsSettings("http://sales-pc:5291", "s3cret").WriteTo(_viewState);
        var state = CreateState();

        await state.LoadCommand.ExecuteAsync();

        (state.Address, state.Key).Should().Be(("http://sales-pc:5291", "s3cret"));
    });

    [Test]
    public Task Save_and_Test_saves_what_was_typed_says_SMS_answered_and_takes_its_orders() => UiThread.RunAsync(async () =>
    {
        _sms.Orders.Add(new SmsOrder(
            "SO-2026-0001", "Confirmed", new DateOnly(2026, 12, 8), null, "Pickup", "Nena Cruz", null, null,
            new DateTime(2026, 12, 7, 8, 0, 0), null, new DateTime(2026, 12, 7, 8, 0, 0), [new SmsOrderLine("PAN-001", "Pandesal", 1, 24m)]));
        var state = CreateState();
        state.Address = "  http://sales-pc:5291 ";
        state.Key = "  ";

        await state.SaveAndTestCommand.ExecuteAsync();

        SmsSettings.ReadFrom(_viewState).Should().Be(new SmsSettings("http://sales-pc:5291", null));
        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Saved. TinapayanSMS answered at http://sales-pc:5291 (Sales Order API version 1).");
        await state.WhenIdleAsync();
        (await new ProductionOrderRepository(CreateDbContextFactory()).GetSummariesAsync(Cancellation))
            .Should().ContainSingle().Which.OrderNumber.Should().Be("SO-2026-0001");
    });

    [Test]
    public Task An_empty_address_turns_the_link_off_and_asks_nothing() => UiThread.RunAsync(async () =>
    {
        new SmsSettings("http://sales-pc:5291", null).WriteTo(_viewState);
        _sms.Unavailable = new SmsUnavailableException("Couldn't reach TinapayanSMS.");
        var state = CreateState();
        state.Address = " ";

        await state.SaveAndTestCommand.ExecuteAsync();

        SmsSettings.ReadFrom(_viewState).IsOn.Should().BeFalse();
        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Saved. Sales orders aren't taken from TinapayanSMS on this PC.");
    });

    [Test]
    public Task When_SMS_doesnt_answer_the_settings_are_still_saved_and_the_error_says_so() => UiThread.RunAsync(async () =>
    {
        _sms.Unavailable = new SmsUnavailableException("Couldn't reach TinapayanSMS at http://nowhere:5291.");
        var state = CreateState();
        state.Address = "http://nowhere:5291";

        await state.SaveAndTestCommand.ExecuteAsync();

        SmsSettings.ReadFrom(_viewState).Address.Should().Be("http://nowhere:5291");
        state.ErrorMessage.Should().Be("Saved. Couldn't reach TinapayanSMS at http://nowhere:5291.");
    });
}
