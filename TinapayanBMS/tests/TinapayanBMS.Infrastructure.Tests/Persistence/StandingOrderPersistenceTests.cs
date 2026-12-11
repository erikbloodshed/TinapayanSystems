using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StandingOrderPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    // Monday 30 November 2026.
    private static readonly DateOnly Monday = new(2026, 11, 30);
    private static readonly DateTime Now = new(2026, 11, 29, 8, 0, 0);

    private StandingOrderRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task A_standing_order_is_saved_with_its_lines_then_updated()
    {
        var store = await AddStoreAsync("Branch 2");
        var repository = CreateRepository();

        var id = await repository.SaveAsync(Standing(store.Id), Cancellation);
        var opened = (await repository.GetAllAsync(Cancellation)).Single();
        opened.Lines = [new StandingOrderLine { ProductId = 2, ProductName = "Ube Roll", Quantity = 20m }, .. opened.Lines];
        await repository.SaveAsync(opened, Cancellation);

        var saved = (await repository.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        saved.Id.Should().Be(id);
        saved.Lines.Select(l => (l.SortOrder, l.ProductName, l.Quantity)).Should().Equal((1, "Ube Roll", 20m), (2, "Pandesal", 100m));

        opened.Name = "Stale";
        var stale = () => repository.SaveAsync(opened, Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task Generate_makes_a_received_order_for_each_of_its_days_once()
    {
        var store = await AddStoreAsync("Branch 2");
        var repository = CreateRepository();
        await repository.SaveAsync(Standing(store.Id), Cancellation);

        var made = await repository.GenerateAsync(Monday, Monday.AddDays(6), Now, Cancellation);
        var again = await repository.GenerateAsync(Monday, Monday.AddDays(13), Now, Cancellation);

        (made, again).Should().Be((2, 2));
        var orders = await new ProductionOrderRepository(CreateDbContextFactory()).GetSummariesAsync(Cancellation);
        orders.Select(o => (o.OrderNumber, o.NeededOn, o.Status, o.Kind, o.Units)).Should().Equal(
            ("Bread 2026-11-30", Monday, OrderStatus.Received, OrderKind.Replenishment, 100m),
            ("Bread 2026-12-03", Monday.AddDays(3), OrderStatus.Received, OrderKind.Replenishment, 100m),
            ("Bread 2026-12-07", Monday.AddDays(7), OrderStatus.Received, OrderKind.Replenishment, 100m),
            ("Bread 2026-12-10", Monday.AddDays(10), OrderStatus.Received, OrderKind.Replenishment, 100m));
    }

    [Test]
    public async Task Deleting_one_keeps_the_orders_it_made()
    {
        var store = await AddStoreAsync("Branch 2");
        var repository = CreateRepository();
        var id = await repository.SaveAsync(Standing(store.Id), Cancellation);
        await repository.GenerateAsync(Monday, Monday, Now, Cancellation);

        await repository.DeleteAsync(id, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().BeEmpty();
        (await new ProductionOrderRepository(CreateDbContextFactory()).GetSummariesAsync(Cancellation)).Should().ContainSingle();
    }

    private static StandingOrder Standing(int storeId) => new()
    {
        StoreId = storeId,
        Name = "Bread",
        Days = OrderDays.Monday | OrderDays.Thursday,
        StartDate = Monday,
        Fulfillment = Fulfillment.Delivery,
        NeededAt = new TimeOnly(6, 0),
        Lines = [new StandingOrderLine { ProductId = 1, ProductName = "Pandesal", Quantity = 100m }],
    };
}
