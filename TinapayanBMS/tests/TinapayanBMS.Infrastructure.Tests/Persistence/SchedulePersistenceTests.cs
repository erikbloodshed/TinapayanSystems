using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>Production Schedules: plans made from accepted orders, numbered, approved, revised.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SchedulePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Saturday = new(2026, 12, 5);
    private static readonly DateTime Now = new(2026, 11, 30, 9, 0, 0);

    private SavedPlanRepository Plans() => new(CreateDbContextFactory());

    private ProductionOrderRepository Orders() => new(CreateDbContextFactory());

    [Test]
    public async Task The_days_accepted_orders_not_on_another_plan_are_offered()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var first = await AcceptedAsync(store.Id, "SO-1", Saturday);
        var second = await AcceptedAsync(store.Id, "SO-2", Saturday);
        await AcceptedAsync(store.Id, "SO-3", Saturday.AddDays(1));
        await Orders().SaveAsync(Order(store.Id, "SO-4", Saturday), Cancellation);
        var plan = await Plans().SaveAsync(Plan(first), Cancellation);

        (await Plans().GetOrdersToScheduleAsync(Saturday, 0, Cancellation)).Select(o => o.OrderNumber).Should().Equal("SO-2");
        (await Plans().GetOrdersToScheduleAsync(Saturday, plan.Id, Cancellation)).Select(o => o.Id).Should().Equal(first, second);
    }

    [Test]
    public async Task A_plan_with_orders_is_numbered_in_sequence_as_its_first_saved()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var first = await Plans().SaveAsync(Plan(await AcceptedAsync(store.Id, "SO-1", Saturday)), Cancellation);
        var second = await Plans().SaveAsync(Plan(await AcceptedAsync(store.Id, "SO-2", Saturday)), Cancellation);
        var plain = await Plans().SaveAsync(new SavedPlan { Name = "No orders", SavedAt = Now, Lines = [Line()] }, Cancellation);

        first.Name = "Renamed";
        var again = await Plans().SaveAsync(first, Cancellation);

        (first.ScheduleNumber, second.ScheduleNumber, plain.ScheduleNumber, again.ScheduleNumber).Should().Be(("PS-2026-0001", "PS-2026-0002", null, "PS-2026-0001"));
    }

    [Test]
    public async Task An_order_isnt_on_two_plans_nor_is_one_not_accepted()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var accepted = await AcceptedAsync(store.Id, "SO-1", Saturday);
        var received = await Orders().SaveAsync(Order(store.Id, "SO-2", Saturday), Cancellation);
        await Plans().SaveAsync(Plan(accepted), Cancellation);

        var twice = () => Plans().SaveAsync(Plan(accepted), Cancellation);
        var unaccepted = () => Plans().SaveAsync(Plan(received), Cancellation);

        (await twice.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Order SO-1 is on the plan Saturday already, so it isn't made twice.");
        (await unaccepted.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Order SO-2 isn't accepted*");
    }

    [Test]
    public async Task An_approved_schedule_is_fixed_until_its_revised_and_then_approved_again()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var plan = await Plans().SaveAsync(Plan(await AcceptedAsync(store.Id, "SO-1", Saturday)), Cancellation);
        var approved = await Plans().ApproveAsync(plan.Id, plan.Version, "Ben Cruz", Now, Cancellation);

        approved.Lines[0].MadeUnits = 40m;
        var results = await Plans().SaveAsync(approved, Cancellation);
        results.Lines[0].Units = 60m;
        var changed = () => Plans().SaveAsync(results, Cancellation);
        var deleted = () => Plans().DeleteAsync(results.Id, results.Version, Cancellation);

        (approved.ApprovedBy, approved.ApprovedAt).Should().Be(("Ben Cruz", Now));
        (await changed.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 is approved, so what it makes can't change*");
        (await deleted.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 is approved: revise it before it's deleted.");

        var current = (await Plans().GetAllAsync(Cancellation)).Single();
        var revised = await Plans().ReviseAsync(current.Id, current.Version, Now, Cancellation);
        revised.Lines[0].Units = 60m;
        var saved = await Plans().SaveAsync(revised, Cancellation);

        (revised.Revision, revised.ApprovedBy, saved.Lines[0].Units).Should().Be((1, null, 60m));
    }

    [Test]
    public async Task An_approval_by_whoever_prepared_it_or_over_another_pcs_save_is_refused()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var plan = await Plans().SaveAsync(Plan(await AcceptedAsync(store.Id, "SO-1", Saturday)), Cancellation);
        var opened = plan.Version;
        plan.Name = "Saved on another PC";
        await Plans().SaveAsync(plan, Cancellation);

        var self = () => Plans().ApproveAsync(plan.Id, plan.Version, "ana reyes", Now, Cancellation);
        var stale = () => Plans().ApproveAsync(plan.Id, opened, "Ben Cruz", Now, Cancellation);

        await self.Should().ThrowAsync<BusinessRuleException>();
        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task A_change_to_an_order_on_an_approved_schedule_waits_for_it_to_be_revised()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        await AddRecipeProductAsync(1, "Pandesal");
        var orderId = await AcceptedAsync(store.Id, "SO-1", Saturday);
        var plan = await Plans().SaveAsync(Plan(orderId), Cancellation);
        await Plans().ApproveAsync(plan.Id, plan.Version, "Ben Cruz", Now, Cancellation);
        var change = Order(store.Id, "SO-1-C1", Saturday);
        change.ChangeOfOrderId = orderId;
        var changeId = await Orders().SaveAsync(change, Cancellation);
        var opened = await Orders().GetAsync(changeId, Cancellation);
        opened!.Status = OrderStatus.Accepted;
        opened.AcceptedAt = Now;

        var refused = () => Orders().SaveAsync(opened, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Order SO-1 is on the approved schedule PS-2026-0001*");
    }

    [Test]
    public async Task An_approved_schedules_sheets_are_numbered_issued_once_and_voided_by_a_revision()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var plan = await Plans().SaveAsync(Plan(await AcceptedAsync(store.Id, "SO-1", Saturday)), Cancellation);
        BatchSheet[] drafts = [Draft(1, 2), Draft(2, 2)];

        var unapproved = () => Plans().IssueSheetsAsync(plan.Id, plan.Version, drafts, Now, Cancellation);
        await unapproved.Should().ThrowAsync<BusinessRuleException>();

        var approved = await Plans().ApproveAsync(plan.Id, plan.Version, "Ben Cruz", Now, Cancellation);
        var issued = await Plans().IssueSheetsAsync(approved.Id, approved.Version, drafts, Now, Cancellation);
        var twice = () => Plans().IssueSheetsAsync(approved.Id, approved.Version, drafts, Now, Cancellation);

        issued.Select(s => (s.Number, s.BatchNumber, s.MakeOn, s.ScheduleRevision)).Should().Equal(
            ("BS-2026-0001", 1, (DateOnly?)Saturday, 0), ("BS-2026-0002", 2, (DateOnly?)Saturday, 0));
        (await twice.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001's Batch Sheets are issued already*");
        (await Plans().GetSheetsToWeighAsync(Cancellation)).Select(s => (s.Sheet.Number, s.ScheduleNumber, s.IsWeighed)).Should().Equal(
            ("BS-2026-0001", "PS-2026-0001", false), ("BS-2026-0002", "PS-2026-0001", false));

        var revised = await Plans().ReviseAsync(approved.Id, approved.Version, Now.AddHours(1), Cancellation);
        var deleted = () => Plans().DeleteAsync(revised.Id, revised.Version, Cancellation);

        (await Plans().GetSheetsAsync(plan.Id, Cancellation)).Should().AllSatisfy(s => s.VoidedAt.Should().Be(Now.AddHours(1)));
        (await Plans().GetSheetsToWeighAsync(Cancellation)).Should().BeEmpty();
        (await deleted.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 has had Batch Sheets issued*");

        var reapproved = await Plans().ApproveAsync(revised.Id, revised.Version, "Ben Cruz", Now, Cancellation);
        var reissued = await Plans().IssueSheetsAsync(reapproved.Id, reapproved.Version, [Draft(1, 1)], Now, Cancellation);
        (reissued.Single().Number, reissued.Single().ScheduleRevision).Should().Be(("BS-2026-0003", 1));
    }

    [Test]
    public async Task Issuing_over_a_save_made_since_is_refused()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        var plan = await Plans().SaveAsync(Plan(await AcceptedAsync(store.Id, "SO-1", Saturday)), Cancellation);
        var approved = await Plans().ApproveAsync(plan.Id, plan.Version, "Ben Cruz", Now, Cancellation);
        approved.Name = "Renamed elsewhere";
        await Plans().SaveAsync(approved, Cancellation);

        var stale = () => Plans().IssueSheetsAsync(approved.Id, plan.Version, [Draft(1, 1)], Now, Cancellation);

        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    private static BatchSheet Draft(int batch, int count) => new()
    {
        RmsSubAssemblyId = 10, MixName = "Pandesal Dough", BatchNumber = batch, BatchCount = count, ForText = "Pandesal 40 pcs", OrdersServed = "SO-1",
    };

    private async Task<int> AcceptedAsync(int storeId, string number, DateOnly day)
    {
        await using var dbContext = CreateDbContext();
        var order = Order(storeId, number, day);
        order.Status = OrderStatus.Accepted;
        order.AcceptedAt = Now;
        dbContext.ProductionOrders.Add(order);
        await dbContext.SaveChangesAsync(Cancellation);
        return order.Id;
    }

    private static ProductionOrder Order(int storeId, string number, DateOnly day) => new()
    {
        Kind = OrderKind.Replenishment,
        StoreId = storeId,
        OrderNumber = number,
        ReceivedAt = Now,
        NeededOn = day,
        Lines = [new ProductionOrderLine { SortOrder = 1, ProductId = 1, ProductName = "Pandesal", Quantity = 40m }],
    };

    private static SavedPlan Plan(int orderId) => new()
    {
        Name = "Saturday",
        SavedAt = Now,
        MakeOn = Saturday,
        PreparedBy = "Ana Reyes",
        Lines = [Line()],
        Orders = [new SavedPlanOrder { ProductionOrderId = orderId }],
    };

    private static SavedPlanLine Line() => new() { ProductId = 1, ProductName = "Pandesal", Units = 40m, Shift = "AM", LineOrOven = "Oven 1" };
}
