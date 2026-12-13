using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.Stock;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Stock;

/// <summary>
/// The Stock screens: a delivery received (a line rejected), the stock cards showing what passed, earliest expiry first, a
/// loss posted with QA's initials; and Settings → Stock's locations.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    [Test]
    public Task A_delivery_is_received_and_its_lots_show_on_the_cards_earliest_expiry_first() => UiThread.RunAsync(async () =>
    {
        var warehouse = await AddStockSetupAsync();
        var receiving = await LoadedAsync(f => new ReceivingState(new StockRepository(f), new PurchaseRepository(f), new StaffRepository(f), new TestClock(Now), Logger), s => s.LoadCommand);

        receiving.Location = receiving.Locations.Single(l => l.Id == warehouse);
        receiving.Receivers.Should().Equal("Pia Santos");
        receiving.ReceivedBy = "Pia Santos";
        receiving.Supplier = "Golden Mills";
        var flour = receiving.Lines[0];
        flour.Material = receiving.Materials.Single(m => m.Name == "Flour");
        flour.Grams = 50000m;
        flour.BuyText.Should().Be("2 bags");
        flour.Lot = "GM-1101";
        flour.Expiry = new DateOnly(2026, 12, 5);
        await receiving.AddLineCommand.ExecuteAsync();
        var older = receiving.Lines[1];
        older.Material = flour.Material;
        older.Grams = 25000m;
        older.Lot = "GM-1099";
        older.Expiry = new DateOnly(2027, 2, 1);
        await receiving.AddLineCommand.ExecuteAsync();
        var sugar = receiving.Lines[2];
        sugar.Material = receiving.Materials.Single(m => m.Name == "Sugar");
        sugar.Grams = 10000m;
        sugar.Lot = "SG-7";
        sugar.Expiry = new DateOnly(2027, 6, 1);
        sugar.IsAccepted = false;
        await receiving.ReceiveCommand.ExecuteAsync();
        receiving.ErrorMessage.Should().StartWith("Say why Sugar's lot SG-7 was rejected");

        sugar.RejectReason = "Wet sacks";
        await receiving.AddLineCommand.ExecuteAsync();
        await receiving.ReceiveCommand.ExecuteAsync();

        receiving.SuccessMessage.Should().Be("RR-2026-0001 was received into Warehouse, with 1 line rejected.");
        (receiving.Lines.Count, receiving.Supplier, receiving.SelectedReceipt?.Number).Should().Be((1, "", "RR-2026-0001"));

        var stock = await LoadedAsync(f => new StockState(new StockRepository(f), new StaffRepository(f), new TestClock(Now), Logger), s => s.LoadCommand);
        stock.Rows.Select(r => (r.Name, r.PrimaryGrams, r.Urgency)).Should().Equal(("Flour", 75000m, LotUrgency.ExpiresSoon));
        await stock.PickAsync(stock.Rows[0]);
        stock.Lots.Select(l => l.Lot.Lot).Should().Equal("GM-1101", "GM-1099");
        stock.CardLocation?.Name.Should().Be("Warehouse");
        stock.Card.Select(c => c.Balance).Should().Equal(50000m, 75000m);

        stock.Show = StockShowOption.Options[1];
        stock.Search = "sug";
        stock.Rows.Select(r => (r.Name, r.HasStock)).Should().Equal(("Sugar", false));
    });

    [Test]
    public Task A_loss_is_posted_by_the_lots_custodian_and_initialled_by_QA() => UiThread.RunAsync(async () =>
    {
        var warehouse = await AddStockSetupAsync();
        await new StockRepository(CreateDbContextFactory()).ReceiveAsync(
            new StockReceipt
            {
                ReceivedAt = Now, LocationId = warehouse, Supplier = "Golden Mills", ReceivedBy = "Pia Santos",
                Lines = [new StockReceiptLine { RmsMaterialId = 1, Quantity = 25000m, Lot = "GM-1101", Expiry = new DateOnly(2027, 3, 1) }],
            },
            Cancellation);
        var stock = await LoadedAsync(f => new StockState(new StockRepository(f), new StaffRepository(f), new TestClock(Now), Logger), s => s.LoadCommand);
        await stock.OpenAsync(1);

        stock.LossLot = stock.Lots.Single();
        stock.Custodians.Should().Equal("Pia Santos");
        stock.LossBy = "Pia Santos";
        stock.LossGrams = 1500m;
        stock.LossReason = "Torn sack";
        stock.RecordLossCommand.CanExecute().Should().BeFalse("QA hasn't initialled it");
        stock.LossConfirmedBy = "Carla Diaz";
        await stock.RecordLossCommand.ExecuteAsync();

        stock.SuccessMessage.Should().Be("The loss of 1,500 g of Flour, lot GM-1101, was posted to Warehouse's card.");
        (stock.Lots.Single().Lot.Grams, stock.Card[^1].NoteText).Should().Be((23500m, "Torn sack · QA Carla Diaz"));
        stock.LossLot.Should().BeNull();
    });

    [Test]
    public Task Locations_are_added_renamed_and_the_pre_weigh_one_kept() => UiThread.RunAsync(async () =>
    {
        await AddStockSetupAsync();
        var settings = await LoadedAsync(f => new StockSettingsState(new StockRepository(f), Logger), s => s.LoadCommand);

        settings.NewName = "Cold Room";
        await settings.AddCommand.ExecuteAsync();
        var cold = settings.Locations.Single(l => l.Name == "Cold Room");
        cold.Name = "Chiller 1";
        await settings.SaveAsync(cold);

        settings.Locations.Select(l => (l.Name, l.StoreText, l.IsPreWeigh)).Should().Equal(
            ("Pre-weigh", "Pre-weigh", true), ("Chiller 1", "Primary storage", false), ("Warehouse", "Primary storage", false));
    });

    private static ILogger Logger => new LoggerConfiguration().CreateLogger();

    private async Task<TState> LoadedAsync<TState>(
        Func<IDbContextFactory<TinapayanBMSDbContext>, TState> make, Func<TState, ScreenCommand> load)
    {
        var state = make(CreateDbContextFactory());
        await load(state).ExecuteAsync();
        return state;
    }
}
