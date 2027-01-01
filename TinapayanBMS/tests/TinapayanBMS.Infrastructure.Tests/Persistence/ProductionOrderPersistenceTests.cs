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
public class ProductionOrderPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int UbeRoll = 11;
    private const int CreamPuff = 12;
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    private ProductionOrderRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task An_order_is_logged_with_its_lines_and_listed_by_needed_date()
    {
        var store = await AddStoreAsync();
        var repository = CreateRepository();

        var later = await repository.SaveAsync(Order(store.Id, "SO-2", Saturday.AddDays(1), (UbeRoll, 10m)), Cancellation);
        var sooner = await repository.SaveAsync(Order(store.Id, "SO-1", Saturday, (UbeRoll, 40m), (CreamPuff, 12m)), Cancellation);

        var summaries = await repository.GetSummariesAsync(Cancellation);
        summaries.Select(s => (s.Id, s.StoreName, s.Units, s.Products)).Should().Equal(
            (sooner, "Main Store", 52m, "Ube Roll, Cream Puff"),
            (later, "Main Store", 10m, "Ube Roll"));
        var order = await repository.GetAsync(sooner, Cancellation);
        order!.Lines.Select(l => (l.SortOrder, l.ProductName, l.Quantity)).Should().Equal((1, "Ube Roll", 40m), (2, "Cream Puff", 12m));
        order.Status.Should().Be(OrderStatus.Received);
    }

    [Test]
    public async Task Each_store_numbers_its_own_orders()
    {
        var main = await AddStoreAsync();
        var branch = await AddStoreAsync("Branch 2");
        var repository = CreateRepository();
        await repository.SaveAsync(Order(main.Id, "SO-1", Saturday, (UbeRoll, 1m)), Cancellation);
        await repository.SaveAsync(Order(branch.Id, "SO-1", Saturday, (UbeRoll, 1m)), Cancellation);

        var refused = () => repository.SaveAsync(Order(main.Id, "so-1", Saturday, (UbeRoll, 1m)), Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Main Store has an order numbered so-1 already.");
    }

    [Test]
    public async Task Accepting_runs_the_checks_again_against_the_days_other_accepted_orders()
    {
        var store = await AddStoreAsync();
        await AddRecipeProductAsync(UbeRoll, "Ube Roll");
        await new ProductRuleRepository(CreateDbContextFactory()).SaveAsync(new ProductRule { RmsProductId = UbeRoll, CachedName = "Ube Roll", DailyCapacity = 100m }, null, Cancellation);
        var repository = CreateRepository();
        var first = await AcceptAsync(repository, await repository.SaveAsync(Order(store.Id, "SO-1", Saturday, (UbeRoll, 70m)), Cancellation));
        var second = await repository.GetAsync(await repository.SaveAsync(Order(store.Id, "SO-2", Saturday, (UbeRoll, 40m)), Cancellation), Cancellation);

        var data = await repository.GetCheckDataAsync(second!, Cancellation);
        second!.Status = OrderStatus.Accepted;
        second.AcceptedAt = new DateTime(2026, 11, 30, 10, 0, 0);
        var refused = () => repository.SaveAsync(second, Cancellation);

        data.AcceptedThatDay.Should().Equal(new Dictionary<int, decimal> { [UbeRoll] = 70m });
        first.Status.Should().Be(OrderStatus.Accepted);
        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("It cannot be accepted as ordered. Ube Roll: 110 on *");
        (await repository.GetAsync(second.Id, Cancellation))!.Status.Should().Be(OrderStatus.Received);
    }

    [Test]
    public async Task An_accepted_orders_products_cant_change_and_it_cant_go_back()
    {
        var store = await AddStoreAsync();
        await AddRecipeProductAsync(UbeRoll, "Ube Roll");
        var repository = CreateRepository();
        var accepted = await AcceptAsync(repository, await repository.SaveAsync(Order(store.Id, "SO-1", Saturday, (UbeRoll, 70m)), Cancellation));

        accepted.Lines[0].Quantity = 80m;
        var changed = () => repository.SaveAsync(accepted, Cancellation);
        var reopened = await repository.GetAsync(accepted.Id, Cancellation);
        reopened!.Status = OrderStatus.Received;
        var back = () => repository.SaveAsync(reopened, Cancellation);

        (await changed.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Order SO-1 is accepted, so its store, dates and products cannot change. A change now is a new order: use Change.");
        (await back.Should().ThrowAsync<BusinessRuleException>()).WithMessage("The order has been accepted. A change now is a new order*");
    }

    [Test]
    public async Task Accepting_a_change_replaces_the_order_it_changes_and_counts_only_the_change()
    {
        var store = await AddStoreAsync();
        await AddRecipeProductAsync(UbeRoll, "Ube Roll");
        await new ProductRuleRepository(CreateDbContextFactory()).SaveAsync(new ProductRule { RmsProductId = UbeRoll, CachedName = "Ube Roll", DailyCapacity = 100m }, null, Cancellation);
        var repository = CreateRepository();
        var original = await AcceptAsync(repository, await repository.SaveAsync(Order(store.Id, "SO-1", Saturday, (UbeRoll, 70m)), Cancellation));
        var change = Order(store.Id, "SO-1-C1", Saturday, (UbeRoll, 90m));
        change.ChangeOfOrderId = original.Id;

        await AcceptAsync(repository, await repository.SaveAsync(change, Cancellation));

        var replaced = await repository.GetAsync(original.Id, Cancellation);
        (replaced!.Status, replaced.ClosedAt).Should().Be((OrderStatus.Replaced, new DateTime(2026, 11, 30, 10, 0, 0)));
    }

    [Test]
    public async Task A_save_over_a_save_made_since_is_refused()
    {
        var store = await AddStoreAsync();
        var repository = CreateRepository();
        var id = await repository.SaveAsync(Order(store.Id, "SO-1", Saturday, (UbeRoll, 10m)), Cancellation);
        var opened = await repository.GetAsync(id, Cancellation);
        var other = await repository.GetAsync(id, Cancellation);
        other!.Notes = "Saved on the other computer";
        await repository.SaveAsync(other, Cancellation);

        opened!.Notes = "Mine";
        var stale = () => repository.SaveAsync(opened, Cancellation);

        (await stale.Should().ThrowAsync<SavedSinceException>()).WithMessage(SavedVersionRules.SavedSinceText("order SO-1"));
    }

    [Test]
    public async Task Only_an_order_still_being_checked_can_be_deleted()
    {
        var store = await AddStoreAsync();
        await AddRecipeProductAsync(UbeRoll, "Ube Roll");
        var repository = CreateRepository();
        var received = await repository.SaveAsync(Order(store.Id, "SO-1", Saturday, (UbeRoll, 10m)), Cancellation);
        var accepted = await AcceptAsync(repository, await repository.SaveAsync(Order(store.Id, "SO-2", Saturday, (UbeRoll, 10m)), Cancellation));

        await repository.DeleteAsync(received, Cancellation);
        var refused = () => repository.DeleteAsync(accepted.Id, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Order SO-2 is accepted, so it stays in the register.");
        (await repository.GetSummariesAsync(Cancellation)).Select(s => s.OrderNumber).Should().Equal("SO-2");
    }

    [Test]
    public async Task The_check_data_lists_only_production_products_and_the_cut_off()
    {
        await AddRecipeProductAsync(UbeRoll, "Ube Roll");
        await AddRecipeProductAsync(CreamPuff, "Trial Puff", stage: "ResearchAndDevelopment");
        await new OrderSettingsRepository(CreateDbContextFactory()).SetAsync(new OrderSettings { CutOffTime = new TimeOnly(15, 0) }, Cancellation);

        var data = await CreateRepository().GetCheckDataAsync(Order(1, "SO-1", Saturday), Cancellation);

        data.ProductsOnList.Should().Equal(new Dictionary<int, string> { [UbeRoll] = "Ube Roll" });
        data.CutOffTime.Should().Be(new TimeOnly(15, 0));
    }

    private static async Task<ProductionOrder> AcceptAsync(ProductionOrderRepository repository, int id)
    {
        var order = await repository.GetAsync(id, Cancellation);
        order!.Status = OrderStatus.Accepted;
        order.AcceptedAt = new DateTime(2026, 11, 30, 10, 0, 0);
        await repository.SaveAsync(order, Cancellation);
        return (await repository.GetAsync(id, Cancellation))!;
    }

    private static ProductionOrder Order(int storeId, string number, DateOnly neededOn, params (int ProductId, decimal Quantity)[] lines) => new()
    {
        Kind = OrderKind.Replenishment,
        StoreId = storeId,
        OrderNumber = number,
        ReceivedAt = new DateTime(2026, 11, 30, 9, 0, 0),
        NeededOn = neededOn,
        Lines =
        [
            .. lines.Select(l => new ProductionOrderLine { ProductId = l.ProductId, ProductName = l.ProductId == UbeRoll ? "Ube Roll" : "Cream Puff", Quantity = l.Quantity }),
        ],
    };
}
