using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>The Material Requirement: worked out for a schedule's revision, and both stores counted against it.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MaterialRequirementPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    private MaterialRequirementRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task A_requirement_is_numbered_once_a_revision_with_each_materials_kits()
    {
        var plan = await ScheduleAsync();
        var dry = await AddGroupAsync("Dry", 1);
        var wet = await AddGroupAsync("Wet", 2);
        await using (var dbContext = CreateDbContext())
        {
            dbContext.MixLineParts.AddRange(
                new MixLinePart { RmsSubAssemblyId = 10, RmsIngredientId = 2, GroupId = wet.Id },
                new MixLinePart { RmsSubAssemblyId = 11, RmsIngredientId = 2, GroupId = dry.Id, Grams = 5m });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var repository = CreateRepository();

        var made = await repository.CreateAsync(plan.Id, [new RequirementDraft(1, "Flour", 600m), new RequirementDraft(2, "Sugar", 400m)], "Ana Reyes", Now, Cancellation);
        var again = () => repository.CreateAsync(plan.Id, [new RequirementDraft(1, "Flour", 600m)], "Ana Reyes", Now, Cancellation);
        var notPlanner = () => repository.CreateAsync(plan.Id, [new RequirementDraft(1, "Flour", 600m)], "Pia Santos", Now, Cancellation);

        (made.Number, made.ScheduleNumber, made.ScheduleRevision, made.ProductionDay).Should().Be(("MRQ-2026-0001", plan.ScheduleNumber!, plan.Revision, Saturday));
        made.Lines.Select(l => (l.MaterialName, l.RequiredGrams, l.Kits)).Should().Equal(("Flour", 600m, "Dry"), ("Sugar", 400m, "Dry, Wet"));
        (await again.Should().ThrowAsync<BusinessRuleException>()).WithMessage($"MRQ-2026-0001 is {plan.ScheduleNumber}'s requirement for this revision already.");
        (await notPlanner.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Pia Santos isn't an active Production Planner*");
    }

    [Test]
    public async Task A_count_keeps_the_cards_balance_of_lots_in_date_on_the_day_beside_it()
    {
        var plan = await ScheduleAsync();
        var repository = CreateRepository();
        var made = await repository.CreateAsync(plan.Id, [new RequirementDraft(1, "Flour", 60000m), new RequirementDraft(2, "Sugar", 400m)], "Ana Reyes", Now, Cancellation);
        var warehouse = (await new StockRepository(CreateDbContextFactory()).GetLocationsAsync(Cancellation)).Single(l => l.Name == "Warehouse").Id;
        await new StockRepository(CreateDbContextFactory()).ReceiveAsync(
            new StockReceipt
            {
                ReceivedAt = Now, LocationId = warehouse, Supplier = "Golden Mills", ReceivedBy = "Pia Santos",
                Lines =
                [
                    new StockReceiptLine { RmsMaterialId = 1, Quantity = 50000m, Lot = "GM-1", Expiry = new DateOnly(2027, 3, 1) },
                    new StockReceiptLine { RmsMaterialId = 1, Quantity = 25000m, Lot = "GM-0", Expiry = new DateOnly(2026, 12, 4) },
                ],
            },
            Cancellation);
        var flour = made.Lines[0].Id;
        var sugar = made.Lines[1].Id;

        var counted = await repository.RecordCountAsync(made.Id, made.Version, StockStore.Primary, new Dictionary<int, decimal?> { [flour] = 48000m, [sugar] = 0m }, "Pia Santos", Now, Cancellation);
        var stale = () => repository.RecordCountAsync(made.Id, made.Version, StockStore.PreWeigh, new Dictionary<int, decimal?> { [flour] = 0m, [sugar] = 0m }, "Dana Go", Now, Cancellation);
        var officerInPreWeigh = () => repository.RecordCountAsync(
            counted.Id, counted.Version, StockStore.PreWeigh, new Dictionary<int, decimal?> { [flour] = 0m, [sugar] = 0m }, "Pia Santos", Now, Cancellation);
        counted = await repository.RecordCountAsync(counted.Id, counted.Version, StockStore.PreWeigh, new Dictionary<int, decimal?> { [flour] = 5000m, [sugar] = 400m }, "Dana Go", Now, Cancellation);

        counted.Lines.Select(l => (l.PrimaryCounted, l.PrimaryCard, l.PreWeighCounted, l.PreWeighCard)).Should().Equal(
            (48000m, 50000m, 5000m, 0m),
            (0m, 0m, 400m, 0m));
        counted.Lines.Select(MaterialRequirementRules.ShortfallOf).Should().Equal(7000m, 0m);
        (counted.PrimaryCountedBy, counted.PreWeighCountedBy).Should().Be(("Pia Santos", "Dana Go"));
        await stale.Should().ThrowAsync<SavedSinceException>();
        (await officerInPreWeigh.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Pia Santos isn't an active Dry or Wet Storekeeper*");
        (await repository.GetAllAsync(Cancellation)).Single().Lines.Select(l => l.PreWeighCounted).Should().Equal(5000m, 400m);
    }

    [Test]
    public async Task A_plan_thats_not_a_schedule_has_no_requirement_and_a_schedule_with_one_is_kept()
    {
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        var plans = new SavedPlanRepository(CreateDbContextFactory());
        var plain = await plans.SaveAsync(new SavedPlan { Name = "Monday", SavedAt = Now, MakeOn = Saturday, Lines = [new() { ProductId = 1, ProductName = "Pandesal", Units = 40m }] }, Cancellation);

        var refused = () => CreateRepository().CreateAsync(plain.Id, [new RequirementDraft(1, "Flour", 600m)], "Ana Reyes", Now, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Monday isn't a Production Schedule*");
    }

    /// <summary>A schedule (PS-2026-0001) for Saturday from an accepted order, with the stock's places and people and Ana Reyes to plan.</summary>
    private async Task<SavedPlan> ScheduleAsync()
    {
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        var store = await AddStoreAsync();
        var order = new ProductionOrder
        {
            Kind = OrderKind.Replenishment, StoreId = store.Id, OrderNumber = "R-1", ReceivedAt = Now, NeededOn = Saturday, Status = OrderStatus.Accepted, AcceptedAt = Now,
            Lines = [new ProductionOrderLine { SortOrder = 1, ProductId = 1, ProductName = "Pandesal", Quantity = 40m }],
        };
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(order);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var plan = await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan
            {
                Name = "Saturday", SavedAt = Now, MakeOn = Saturday, PreparedBy = "Ana Reyes",
                Lines = [new SavedPlanLine { ProductId = 1, ProductName = "Pandesal", Units = 40m }],
                Orders = [new SavedPlanOrder { ProductionOrderId = order.Id }],
            },
            Cancellation);
        return plan;
    }
}
