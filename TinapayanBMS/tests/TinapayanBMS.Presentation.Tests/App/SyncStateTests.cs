using AwesomeAssertions;
using Serilog;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.App;

/// <summary>
/// The title bar's Sync against a real database, RMS stood in for: what it says it copied, when the copy was made, and
/// a failure, which is said even when it came before any page listened. The WPF app's SyncViewModelTests, ported.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SyncStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 10, 31, 7, 42, 0);

    private readonly FakeRmsRecipeSource _rms = new();
    private readonly FakeSmsOrderSource _sms = new();
    private readonly InMemoryViewStateStore _viewState = new();

    private SyncState CreateState()
    {
        var factory = CreateDbContextFactory();
        var copy = new RecipeCopyRepository(factory);
        var clock = new TestClock(Now);
        var orders = new SmsOrderImport(_sms, new ProductionOrderRepository(factory), new StoreRepository(factory), _viewState);
        return new SyncState(new RmsSync(_rms, copy, clock), orders, copy, clock, new LoggerConfiguration().CreateLogger());
    }

    private void AddBusiness()
    {
        _rms.Ingredients.Add(new(1, "Flour", 1, "Flour", "Purchased"));
        _rms.Mixes[10] = new(new(10, "Sweet Dough", 1, "Dough", 1, 1000m, null), [new(1, "Flour", 1000m, true)]);
        _rms.AddProduct(100, "Plain Roll", 10, 25m);
    }

    [Test]
    public async Task Before_the_first_sync_it_says_so()
    {
        var state = CreateState();

        await state.LoadAsync();

        state.SyncedText.Should().Be("Never synced from TinapayanRMS");
    }

    [Test]
    public async Task Sync_says_what_it_copied_and_when()
    {
        AddBusiness();
        var state = CreateState();
        var told = new List<SyncFinished>();
        state.Finished += told.Add;

        await state.SyncCommand.ExecuteAsync();

        told.Should().Equal(new SyncFinished(true, "Synced from TinapayanRMS: 1 mix, 1 ingredient and 1 product."));
        state.SyncedText.Should().StartWith("Synced today, ").And.EndWith(" · 1 mix");
        state.IsSyncing.Should().BeFalse();
        state.SyncCommand.CanExecute().Should().BeTrue("Sync can be pressed again once it is done");
    }

    [Test]
    public async Task A_quiet_sync_says_nothing_unless_it_fails()
    {
        AddBusiness();
        var state = CreateState();
        var told = new List<SyncFinished>();
        state.Finished += told.Add;

        await state.SyncQuietlyAsync();

        told.Should().Equal(new SyncFinished(true, null));
        state.Last.Should().NotBeNull();
    }

    [Test]
    public async Task A_sync_that_fails_says_why_and_keeps_the_last_copys_time()
    {
        AddBusiness();
        await SyncAsync(_rms, Now.AddDays(-1));
        _rms.Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS at http://localhost:5290.");
        var state = CreateState();
        var told = new List<SyncFinished>();
        state.Finished += told.Add;
        await state.LoadAsync();

        await state.SyncQuietlyAsync();

        told.Should().Equal(new SyncFinished(false, "Could not sync from TinapayanRMS: Could not reach TinapayanRMS at http://localhost:5290."));
        state.SyncedText.Should().StartWith("Synced yesterday, ");
        state.TakeUnshownFailure().Should().BeNull("a page heard of it");
    }

    [Test]
    public async Task A_failure_before_any_page_listened_is_kept_for_the_first_that_does_once()
    {
        _rms.Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS at http://localhost:5290.");
        var state = CreateState();

        await state.SyncQuietlyAsync();

        state.TakeUnshownFailure().Should().Be("Could not sync from TinapayanRMS: Could not reach TinapayanRMS at http://localhost:5290.");
        state.TakeUnshownFailure().Should().BeNull("it is shown once, by the page that took it");
    }

    [Test]
    public async Task Sync_takes_SMS_sales_orders_and_says_how_many()
    {
        AddBusiness();
        new SmsSettings("http://sms-pc:5291", null).WriteTo(_viewState);
        _sms.Orders.Add(new SmsOrder(
            "SO-2026-0001", "Confirmed", new DateOnly(2026, 11, 2), null, "Pickup", "Nena Cruz", null, null, Now, null, Now,
            [new SmsOrderLine("PAN-001", "Plain Roll", 100, 24m)]));
        var state = CreateState();
        var told = new List<SyncFinished>();
        state.Finished += told.Add;

        await state.SyncCommand.ExecuteAsync();

        told.Should().Equal(
            new SyncFinished(true, "Synced from TinapayanRMS: 1 mix, 1 ingredient and 1 product."),
            new SyncFinished(true, "From TinapayanSMS: 1 new sales order, 0 updated and 0 cancelled."));
    }

    [Test]
    public async Task SMS_out_of_reach_is_said_on_its_own_and_the_recipes_still_come()
    {
        AddBusiness();
        new SmsSettings("http://sms-pc:5291", null).WriteTo(_viewState);
        _sms.Unavailable = new SmsUnavailableException("Could not reach TinapayanSMS at http://sms-pc:5291.");
        var state = CreateState();
        var told = new List<SyncFinished>();
        state.Finished += told.Add;

        await state.SyncQuietlyAsync();

        told.Should().Equal(
            new SyncFinished(true, null),
            new SyncFinished(false, "Could not take sales orders from TinapayanSMS: Could not reach TinapayanSMS at http://sms-pc:5291."));
        state.Last.Should().NotBeNull();
    }
}
