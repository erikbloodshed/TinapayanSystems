using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Stock;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Stock;

/// <summary>
/// Stock → Requirements and Adjustments: a schedule's requirement worked out from the recipe copy, both stores counted
/// against it, a short material and a count unlike its card; then that difference raised, investigated, approved and posted.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequirementsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 1;
    private const int Water = 2;
    private const int SweetDough = 10;
    private const int PlainRoll = 100;
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    [Test]
    public Task A_schedules_requirement_is_worked_out_and_both_stores_counted_against_it() => UiThread.RunAsync(async () =>
    {
        var plan = await ScheduleAsync();
        var factory = CreateDbContextFactory();
        var state = new RequirementsState(
            new SavedPlanRepository(factory), new RecipeCopyRepository(factory), new MaterialRequirementRepository(factory), new StaffRepository(factory),
            new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();

        state.SchedulesToWorkOut.Select(RequirementsState.ScheduleText).Should().Equal($"{plan.ScheduleNumber} rev {plan.Revision} · Sat 5 Dec");
        state.ScheduleToWorkOut = state.SchedulesToWorkOut[0];
        state.ComputedBy = "Ana Reyes";
        await state.WorkOutCommand.ExecuteAsync();

        state.SuccessMessage.Should().StartWith("MRQ-2026-0001 was worked out");
        state.SchedulesToWorkOut.Should().BeEmpty("its revision has its requirement");
        state.Lines.Select(l => (l.Line.MaterialName, l.RequiredText)).Should().Equal(("Flour", "600"), ("Water", "400"));
        RequirementsState.StatusText(state.Selected!).Should().Be("To count");

        state.Lines[0].Primary = 600m;
        state.Lines[1].Primary = 0m;
        state.Lines[0].PreWeigh = 0m;
        state.Lines[1].PreWeigh = 100m;
        state.PreWeighCountedBy = "Dana Go";
        await state.CountPreWeighCommand.ExecuteAsync();
        state.Lines.Select(l => l.Primary).Should().Equal([600m, 0m], "what's typed for primary storage stays while pre-weigh's count is recorded");

        state.PrimaryCountedBy = "Pia Santos";
        await state.CountPrimaryCommand.ExecuteAsync();
        state.SuccessMessage.Should().EndWith("1 differ from the cards: raise a Stock Adjustment Request for each, on the Adjustments tab.");
        (state.Lines[0].PrimaryDiffers, state.Lines[0].PrimaryCardText).Should().Be((true, "0"));

        state.Lines.Select(l => l.ShortfallText).Should().Equal("None", "300");
        RequirementsState.StatusText(state.Selected!).Should().Be("1 short");
    });

    [Test]
    public Task A_difference_is_raised_investigated_approved_and_posted() => UiThread.RunAsync(async () =>
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement | StaffRoles.PurchasingAndWarehouseOfficer);
        var factory = CreateDbContextFactory();
        await new StockRepository(factory).ReceiveAsync(
            new StockReceipt
            {
                ReceivedAt = Now, LocationId = warehouse, Supplier = "Golden Mills", ReceivedBy = "Pia Santos",
                Lines = [new StockReceiptLine { RmsMaterialId = Flour, Quantity = 25000m, Lot = "GM-1101", Expiry = new DateOnly(2027, 3, 1) }],
            },
            Cancellation);
        var state = new AdjustmentsState(new StockRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();

        state.LotToRaise = state.Lots.Single();
        state.Raisers.Should().Equal("Pia Santos", "Uma Lim");
        state.Counted = 24000m;
        state.RaisedBy = "Uma Lim";
        await state.RaiseCommand.ExecuteAsync();
        state.SuccessMessage.Should().StartWith("SAR-2026-0001 was raised for Flour, lot GM-1101.");
        (state.Step, AdjustmentsState.DifferenceText(state.Selected!)).Should().Be((AdjustmentStep.ToInvestigate, "−1,000 g"));

        state.Cause = "A torn sack not recorded as a loss";
        state.Investigator = "Ana Reyes";
        await state.InvestigateCommand.ExecuteAsync();
        state.Step.Should().Be(AdjustmentStep.ToDecide);
        state.Deciders.Should().BeEmpty("Uma Lim raised it, and no one else is Upper Management");

        await AddStaffAsync("Vic Sy", StaffRoles.UpperManagement);
        await state.LoadCommand.ExecuteAsync();
        state.Deciders.Should().Equal("Vic Sy");
        state.Decider = "Vic Sy";
        await state.ApproveCommand.ExecuteAsync();
        state.Poster = "Pia Santos";
        await state.PostCommand.ExecuteAsync();

        state.SuccessMessage.Should().Be("SAR-2026-0001 was posted: −1,000 g on Warehouse's card for Flour, lot GM-1101.");
        (state.Step, state.Lots.Single().Lot.Grams).Should().Be((AdjustmentStep.Posted, 24000m));
    });

    /// <summary>
    /// The recipe copy (Plain Roll, 25 g of a 1,000 g Sweet Dough of 600 g flour and 400 g water), the stock's places and
    /// people with Ana Reyes to plan, and a schedule of 40 Plain Rolls for Saturday from an accepted order.
    /// </summary>
    private async Task<SavedPlan> ScheduleAsync()
    {
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        var rms = new FakeRmsRecipeSource();
        rms.Ingredients.AddRange([new(Flour, "Flour", 1, "Flour", "Purchased"), new(Water, "Water", 2, "Liquids", "Purchased")]);
        rms.Mixes[SweetDough] = new(new(SweetDough, "Sweet Dough", 1, "Dough", 1, 1000m, null), [new(Flour, "Flour", 600m, true), new(Water, "Water", 400m, false)]);
        rms.Materials.AddRange([new(Flour, "Flour", "Ingredient", "g", 0.05m, "sack", 25000m, 1250m), new(Water, "Water", "Ingredient", "g", 0m, null, 1m, null)]);
        rms.AddProduct(PlainRoll, "Plain Roll", SweetDough, 25m);
        await SyncAsync(rms);
        var store = await AddStoreAsync();
        var order = new ProductionOrder
        {
            Kind = OrderKind.Replenishment, StoreId = store.Id, OrderNumber = "R-1", ReceivedAt = Now, NeededOn = Saturday, Status = OrderStatus.Accepted, AcceptedAt = Now,
            Lines = [new ProductionOrderLine { SortOrder = 1, ProductId = PlainRoll, ProductName = "Plain Roll", Quantity = 40m }],
        };
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(order);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        return await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan
            {
                Name = "Saturday", SavedAt = Now, MakeOn = Saturday, PreparedBy = "Ana Reyes",
                Lines = [new SavedPlanLine { ProductId = PlainRoll, ProductName = "Plain Roll", Units = 40m }],
                Orders = [new SavedPlanOrder { ProductionOrderId = order.Id }],
            },
            Cancellation);
    }
}
