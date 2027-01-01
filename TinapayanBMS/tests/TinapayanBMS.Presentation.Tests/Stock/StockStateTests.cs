using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Stock;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Stock;

/// <summary>
/// The Stock screen: the stock cards, earliest expiry first, and a loss posted with QA's initials.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    [Test]
    public Task The_lots_show_on_the_cards_earliest_expiry_first() => UiThread.RunAsync(async () =>
    {
        await AddStockSetupAsync();
        await AddLotAsync("GM-1099", 25000m, new DateOnly(2027, 2, 1));
        await AddLotAsync("GM-1101", 50000m, new DateOnly(2026, 12, 5));
        await AddLotAsync("SALT", 1000m, StockMovement.NoExpiry);

        var stock = await LoadedAsync();
        stock.Rows.Select(r => (r.Name, r.Grams, r.EarliestText, r.Urgency)).Should().Equal(("Flour", 76000m, "5 Dec 2026", LotUrgency.ExpiresSoon));
        await stock.PickAsync(stock.Rows[0]);
        stock.Lots.Select(l => (l.Lot.Lot, l.ExpiryText)).Should().Equal(("GM-1101", "5 Dec 2026"), ("GM-1099", "1 Feb 2027"), ("SALT", "No expiry"));
        stock.Card.Select(c => (c.KindText, c.Balance)).Should().Equal(("From the warehouse", 25000m), ("From the warehouse", 75000m), ("From the warehouse", 76000m));

        stock.Show = StockShowOption.Options[1];
        stock.Search = "sug";
        stock.Rows.Select(r => (r.Name, r.HasStock)).Should().Equal(("Sugar", false));
    });

    [Test]
    public Task A_loss_is_posted_by_the_lots_custodian_and_initialled_by_QA() => UiThread.RunAsync(async () =>
    {
        await AddStockSetupAsync();
        await AddLotAsync("GM-1101", 25000m, new DateOnly(2027, 3, 1));
        var stock = await LoadedAsync();
        await stock.OpenAsync(1);

        stock.LossLot = stock.Lots.Single();
        stock.Custodians.Should().Equal("Dana Go", "Fe Ramos");
        stock.LossBy = "Dana Go";
        stock.LossGrams = 1500m;
        stock.LossReason = "Torn sack";
        stock.RecordLossCommand.CanExecute().Should().BeFalse("QA has not initialled it");
        stock.LossConfirmedBy = "Carla Diaz";
        await stock.RecordLossCommand.ExecuteAsync();

        stock.SuccessMessage.Should().Be("The loss of 1,500 g of Flour, lot GM-1101, was posted to its card.");
        (stock.Lots.Single().Lot.Grams, stock.Card[^1].NoteText).Should().Be((23500m, "Torn sack · QA Carla Diaz"));
        stock.LossLot.Should().BeNull();
    });

    private async Task<StockState> LoadedAsync()
    {
        var factory = CreateDbContextFactory();
        var state = new StockState(new StockRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
