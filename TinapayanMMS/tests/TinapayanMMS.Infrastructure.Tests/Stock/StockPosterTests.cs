using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;
using TinapayanMMS.Infrastructure.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.Infrastructure.Tests.Stock;

/// <summary>StockPoster (docs/adr/0022): the only writer of levels and movements.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockPosterTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly StockPlace A1 = new(Location.WarehouseId, "A1");

    [Test]
    public async Task A_level_never_goes_below_zero_and_the_refusal_names_the_item_lot_and_place()
    {
        var (user, flour, lot) = await SeedAsync();
        var poster = new StockPoster(CreateDbContextFactory());
        await poster.PostAsync([In(flour, lot, 10m)], user.Id, Cancellation);

        var taking = () => poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 10.5m, A1, null, "MIS", 1, "MIS-2026-0001")], user.Id, Cancellation);

        await taking.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 10 kg of Flour lot L1 is at Warehouse/A1, short of the 10.5 kg it would take.");
        (await LevelsAsync()).Should().Equal(10m);
    }

    [Test]
    public async Task A_level_goes_below_zero_where_the_shop_allows_it_and_the_movements_still_add_up()
    {
        var (user, flour, lot) = await SeedAsync();
        await AllowNegativeStockAsync();
        var poster = new StockPoster(CreateDbContextFactory());
        await poster.PostAsync([In(flour, lot, 10m)], user.Id, Cancellation);

        // The receipt of the rest isn't typed in yet, so the release takes the place below 0 (docs/adr/0022).
        await poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 10.5m, A1, null, "MIS", 1, "MIS-2026-0001")], user.Id, Cancellation);

        await using var dbContext = CreateDbContext();
        (await AllLevelsAsync()).Should().Equal(-0.5m);
        var movements = await dbContext.StockMovements.ToListAsync(Cancellation);
        var net = movements.Sum(m => (m.ToLocationId is null ? -m.Quantity : 0m) + (m.FromLocationId is null ? m.Quantity : 0m));
        (await AllLevelsAsync()).Sum().Should().Be(net, "the levels still add up to the movements");
        // A movement's figure stays above 0: its direction is its From and To places' (docs/adr/0022).
        movements.Should().AllSatisfy(m => m.Quantity.Should().BePositive());
    }

    [Test]
    public async Task A_level_below_zero_is_taken_back_up_by_the_receipt_typed_in_after()
    {
        var (user, flour, lot) = await SeedAsync();
        await AllowNegativeStockAsync();
        var poster = new StockPoster(CreateDbContextFactory());

        await poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 4m, A1, null, "MIS", 1, "MIS-2026-0001")], user.Id, Cancellation);
        var below = await AllLevelsAsync();
        await poster.PostAsync([In(flour, lot, 10m)], user.Id, Cancellation);

        below.Should().Equal(-4m);
        (await AllLevelsAsync()).Should().Equal(6m);
    }

    [Test]
    public async Task Turning_negative_stock_off_again_refuses_the_next_posting_below_zero()
    {
        var (user, flour, lot) = await SeedAsync();
        await AllowNegativeStockAsync();
        var poster = new StockPoster(CreateDbContextFactory());
        await poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 4m, A1, null, "MIS", 1, "MIS-2026-0001")], user.Id, Cancellation);
        await AllowNegativeStockAsync(false);

        var taking = () => poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 1m, A1, null, "MIS", 2, "MIS-2026-0002")], user.Id, Cancellation);

        await taking.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only -4 kg of Flour lot L1 is at Warehouse/A1, short of the 1 kg it would take.");
        // What's already below 0 stays as it is: a receipt typed in after, or a count, puts it right (docs/adr/0022).
        (await AllLevelsAsync()).Should().Equal(-4m);
    }

    [Test]
    public async Task Movements_add_up_to_the_levels_and_a_new_sublocation_is_remembered()
    {
        var (user, flour, lot) = await SeedAsync();
        var production = await SeedDepartmentAsync("Production");
        var poster = new StockPoster(CreateDbContextFactory());

        await poster.PostAsync([In(flour, lot, 25m), In(flour, lot, 25m)], user.Id, Cancellation);
        await poster.PostAsync([new StockPosting(StockMovementType.Transfer, flour, lot, 20m, A1, new StockPlace(Location.WarehouseId, "B2"), "ST", 1, "ST-2026-0001")], user.Id, Cancellation);
        await poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 5m, new StockPlace(Location.WarehouseId, "b2"), null, "MIS", 1, "MIS-2026-0001", production)], user.Id, Cancellation);

        await using var dbContext = CreateDbContext();
        var movements = await dbContext.StockMovements.ToListAsync(Cancellation);
        var net = movements.Sum(m => (m.ToLocationId is null ? -m.Quantity : 0m) + (m.FromLocationId is null ? m.Quantity : 0m));
        (await LevelsAsync()).Sum().Should().Be(net).And.Be(45m);
        (await LevelsAsync()).Should().BeEquivalentTo([30m, 15m]);
        (await dbContext.Set<Sublocation>().OrderBy(s => s.Name).Select(s => s.Name).ToListAsync(Cancellation)).Should().Equal("A1", "B2");
        movements.Single(m => m.Type == StockMovementType.Release).DepartmentId.Should().Be(production);
    }

    [Test]
    public async Task Two_receipts_of_one_item_posted_at_once_both_count()
    {
        var (user, flour, lot) = await SeedAsync();

        // Each its own connection and transaction, as two PCs' saves are.
        async Task PostOneAsync()
        {
            var unitOfWork = new SharedTransactionDbContextFactory(ConnectionString);
            await unitOfWork.RunAsync(
                async () =>
                {
                    await new StockPoster(unitOfWork).PostAsync([In(flour, lot, 7m)], user.Id, Cancellation);
                    return true;
                },
                Cancellation);
        }

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(PostOneAsync)));

        (await LevelsAsync()).Should().Equal(42m);
    }

    [Test]
    public async Task A_lot_is_one_per_item_number_and_expiry_a_lot_with_none_included()
    {
        var (_, flour, _) = await SeedAsync();
        var poster = new StockPoster(CreateDbContextFactory());
        var received = new DateOnly(2026, 12, 9);

        var first = await poster.LotForAsync(flour, "X", null, received, null, Cancellation);
        var again = await poster.LotForAsync(flour, "X", null, received, null, Cancellation);
        var dated = await poster.LotForAsync(flour, "X", new DateOnly(2027, 3, 1), received, null, Cancellation);

        again.Should().Be(first);
        dated.Should().NotBe(first);
    }

    [Test]
    public async Task A_rescale_multiplies_only_that_items_levels_and_movements()
    {
        var (user, flour, lot) = await SeedAsync();
        int sugar, sugarLot;
        await using (var dbContext = CreateDbContext())
        {
            var item = new Item { Name = "Sugar", StandardUnitId = await dbContext.UnitsOfMeasure.Select(u => u.Id).SingleAsync(Cancellation) };
            dbContext.Items.Add(item);
            await dbContext.SaveChangesAsync(Cancellation);
            var itsLot = new StockLot { ItemId = item.Id, LotNumber = "S", ReceivedOn = new DateOnly(2026, 12, 9) };
            dbContext.StockLots.Add(itsLot);
            await dbContext.SaveChangesAsync(Cancellation);
            (sugar, sugarLot) = (item.Id, itsLot.Id);
        }

        var poster = new StockPoster(CreateDbContextFactory());
        await poster.PostAsync([In(flour, lot, 12.5m), In(sugar, sugarLot, 3m)], user.Id, Cancellation);
        await poster.PostAsync([new StockPosting(StockMovementType.Release, flour, lot, 2.5m, A1, null, "MIS", 1, "MIS-2026-0001")], user.Id, Cancellation);

        await poster.RescaleAsync(flour, 1000m, Cancellation);

        await using var db = CreateDbContext();
        (await db.StockLevels.Where(l => l.ItemId == flour).Select(l => l.Quantity).SingleAsync(Cancellation)).Should().Be(10_000m);
        (await db.StockMovements.Where(m => m.ItemId == flour).OrderBy(m => m.Id).Select(m => m.Quantity).ToListAsync(Cancellation)).Should().Equal(12_500m, 2_500m);
        (await db.StockLevels.Where(l => l.ItemId == sugar).Select(l => l.Quantity).SingleAsync(Cancellation)).Should().Be(3m, "another item's stock stays as it was");
        (await db.StockMovements.Where(m => m.ItemId == sugar).Select(m => m.Quantity).SingleAsync(Cancellation)).Should().Be(3m);
    }

    private static StockPosting In(int item, int lot, decimal quantity) =>
        new(StockMovementType.Receipt, item, lot, quantity, null, A1, FormNumbers.PurchaseOrders, 1, "PO-2026-0001");

    // Settings → Stock and Purchasing's negative stock (docs/adr/0022), as the shop's administrator turns it on.
    private async Task AllowNegativeStockAsync(bool allows = true)
    {
        await using var dbContext = CreateDbContext();
        var stored = await dbContext.StoresSettings.SingleOrDefaultAsync(Cancellation);
        if (stored is null)
        {
            dbContext.StoresSettings.Add(new StoresSettings { AllowsNegativeStock = allows });
        }
        else
        {
            stored.AllowsNegativeStock = allows;
        }

        await dbContext.SaveChangesAsync(Cancellation);
    }

    // Every level, a negative one included, which LevelsAsync leaves out.
    private async Task<List<decimal>> AllLevelsAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.StockLevels.Where(l => l.Quantity != 0).OrderByDescending(l => l.Quantity).Select(l => l.Quantity).ToListAsync(Cancellation);
    }

    private async Task<List<decimal>> LevelsAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.StockLevels.Where(l => l.Quantity > 0).OrderByDescending(l => l.Quantity).Select(l => l.Quantity).ToListAsync(Cancellation);
    }

    private async Task<(User User, int Flour, int Lot)> SeedAsync()
    {
        var user = await SeedUserAsync("keeper");
        await using var dbContext = CreateDbContext();
        var kg = new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" };
        dbContext.UnitsOfMeasure.Add(kg);
        await dbContext.SaveChangesAsync(Cancellation);
        var flour = new Item { Name = "Flour", StandardUnitId = kg.Id };
        dbContext.Items.Add(flour);
        await dbContext.SaveChangesAsync(Cancellation);
        var lot = new StockLot { ItemId = flour.Id, LotNumber = "L1", ReceivedOn = new DateOnly(2026, 12, 9) };
        dbContext.StockLots.Add(lot);
        await dbContext.SaveChangesAsync(Cancellation);
        return (user, flour.Id, lot.Id);
    }
}
