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
public class StaffPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private StaffRepository Staff() => new(CreateDbContextFactory());

    [Test]
    public async Task A_member_is_added_given_roles_and_made_inactive()
    {
        var id = await Staff().SaveAsync(new StaffMember { Name = " Ben Cruz ", Roles = StaffRoles.ProductionSupervisor }, Cancellation);
        var opened = (await Staff().GetAllAsync(Cancellation)).Single();
        await Staff().SaveAsync(new StaffMember { Id = id, Name = "Ben Cruz", Roles = StaffRoles.ProductionSupervisor | StaffRoles.QualityAssurance, IsActive = false, Version = opened.Version }, Cancellation);

        var saved = (await Staff().GetAllAsync(Cancellation)).Single();
        (saved.Name, saved.Roles, saved.IsActive).Should().Be(("Ben Cruz", StaffRoles.ProductionSupervisor | StaffRoles.QualityAssurance, false));

        var stale = () => Staff().SaveAsync(new StaffMember { Id = id, Name = "Ben", Roles = StaffRoles.LineLead, Version = opened.Version }, Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task Two_members_dont_share_a_name()
    {
        await AddStaffAsync("Ben Cruz", StaffRoles.LineLead);

        var refused = () => Staff().SaveAsync(new StaffMember { Name = "ben cruz", Roles = StaffRoles.LineLead }, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("There's a member of staff called ben cruz already.");
    }

    [Test]
    public async Task A_schedule_is_approved_only_by_a_production_supervisor_and_prepared_by_a_planner()
    {
        var store = await AddStoreAsync();
        await AddShopStaffAsync();
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(new ProductionOrder
            {
                Kind = OrderKind.Replenishment, StoreId = store.Id, OrderNumber = "R-1", ReceivedAt = new DateTime(2026, 11, 30, 9, 0, 0),
                NeededOn = new DateOnly(2026, 12, 5), Status = OrderStatus.Accepted,
                Lines = [new ProductionOrderLine { SortOrder = 1, ProductId = 1, ProductName = "Pandesal", Quantity = 40m }],
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var plans = new SavedPlanRepository(CreateDbContextFactory());
        var orderId = (await new ProductionOrderRepository(CreateDbContextFactory()).GetSummariesAsync(Cancellation)).Single().Id;
        var plan = await plans.SaveAsync(
            new SavedPlan
            {
                Name = "Saturday", SavedAt = new DateTime(2026, 11, 30, 9, 0, 0), PreparedBy = "Ana Reyes",
                Lines = [new SavedPlanLine { ProductId = 1, ProductName = "Pandesal", Units = 40m }],
                Orders = [new SavedPlanOrder { ProductionOrderId = orderId }],
            },
            Cancellation);

        var byQa = () => plans.ApproveAsync(plan.Id, plan.Version, "Carla Diaz", new DateTime(2026, 11, 30, 10, 0, 0), Cancellation);

        (await byQa.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Carla Diaz isn't an active Production Supervisor in Settings → Staff*");
    }
}
