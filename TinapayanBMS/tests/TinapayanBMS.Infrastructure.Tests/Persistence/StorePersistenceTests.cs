using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StorePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private StoreRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task A_store_is_added_updated_and_listed_by_name()
    {
        var repository = CreateRepository();
        await AddStoreAsync("Main Store");

        var id = await repository.SaveAsync(new Store { Name = " Branch 2 " }, Cancellation);
        var opened = (await repository.GetAllAsync(Cancellation)).Single(s => s.Id == id);
        await repository.SaveAsync(new Store { Id = id, Name = "Branch Two", IsActive = false, Version = opened.Version }, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Select(s => (s.Name, s.IsActive)).Should().Equal(("Branch Two", false), ("Main Store", true));
    }

    [Test]
    public async Task A_name_another_store_has_is_refused_ignoring_case()
    {
        await AddStoreAsync("Branch 2");

        var refused = () => CreateRepository().SaveAsync(new Store { Name = "branch 2" }, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("There's a store called branch 2 already.");
    }

    [Test]
    public async Task An_update_over_a_save_made_since_is_refused()
    {
        var repository = CreateRepository();
        var store = await AddStoreAsync("Branch 2");
        var opened = (await repository.GetAllAsync(Cancellation)).Single();
        await repository.SaveAsync(new Store { Id = store.Id, Name = "Branch Two", IsActive = true, Version = opened.Version }, Cancellation);

        var stale = () => repository.SaveAsync(new Store { Id = store.Id, Name = "Branch 3", IsActive = true, Version = opened.Version }, Cancellation);

        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task A_store_with_orders_cant_be_deleted_but_one_without_can()
    {
        var repository = CreateRepository();
        var used = await AddStoreAsync("Branch 2");
        var unused = await AddStoreAsync("Branch 3");
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(new ProductionOrder
            {
                Kind = OrderKind.Replenishment, StoreId = used.Id, OrderNumber = "R-1", ReceivedAt = new DateTime(2026, 11, 30, 9, 0, 0),
                NeededOn = new DateOnly(2026, 12, 1),
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var refused = () => repository.DeleteAsync(used.Id, Cancellation);
        await repository.DeleteAsync(unused.Id, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Branch 2 has orders in the register*Untick Active instead*");
        (await repository.GetAllAsync(Cancellation)).Select(s => s.Name).Should().Equal("Branch 2");
    }

    [Test]
    public async Task The_order_settings_cut_off_is_kept()
    {
        var repository = new OrderSettingsRepository(CreateDbContextFactory());

        (await repository.GetAsync(Cancellation)).CutOffTime.Should().BeNull();
        await repository.SetAsync(new OrderSettings { CutOffTime = new TimeOnly(15, 0) }, Cancellation);
        await repository.SetAsync(new OrderSettings { CutOffTime = new TimeOnly(16, 30) }, Cancellation);

        (await repository.GetAsync(Cancellation)).CutOffTime.Should().Be(new TimeOnly(16, 30));
    }
}
