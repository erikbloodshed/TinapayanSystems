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
/// Stock → Purchases and Receiving: a requirement's shortfall bought in whole bags, approved, its price above the approval
/// sent back and approved again, placed, then received against on Receiving, which fills in what's to come.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchasesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    [Test]
    public Task A_shortfall_is_bought_approved_placed_and_received_against() => UiThread.RunAsync(async () =>
    {
        var warehouse = await SetUpAsync();
        var factory = CreateDbContextFactory();
        var purchases = new PurchasesState(
            new PurchaseRepository(factory), new MaterialRequirementRepository(factory), new StockRepository(factory), new StaffRepository(factory),
            new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await purchases.LoadCommand.ExecuteAsync();

        purchases.RequirementToBuy = purchases.RequirementsToBuy.Single();
        (purchases.DraftsText, purchases.NeededBy).Should().Be(("Flour 3 bags", new DateOnly(2026, 12, 4)));
        purchases.Supplier = "Golden Mills";
        purchases.RaisedBy = "Pia Santos";
        await purchases.RaiseCommand.ExecuteAsync();
        purchases.SuccessMessage.Should().StartWith("PO-2026-0001 was raised for MRQ-2026-0001's shortfall.");
        purchases.RequirementsToBuy.Should().BeEmpty("the flour is on a purchase now");
        purchases.Deciders.Should().Equal("Uma Lim");

        purchases.Decider = "Uma Lim";
        await purchases.ApproveCommand.ExecuteAsync();
        purchases.ConfirmedCost = 4000m;
        purchases.OrderedBy = "Pia Santos";
        await purchases.PlaceCommand.ExecuteAsync();
        purchases.SuccessMessage.Should().Be("Golden Mills's price of 4,000.00 is above the 3,750.00 approved, so PO-2026-0001 goes back to Upper Management at that price before it's ordered.");
        purchases.Step.Should().Be(PurchaseStep.ToApprove);

        purchases.Decider = "Uma Lim";
        await purchases.ApproveCommand.ExecuteAsync();
        purchases.OrderedBy = "Pia Santos";
        await purchases.PlaceCommand.ExecuteAsync();
        (purchases.Step, PurchasesState.StepText(purchases.Selected!)).Should().Be((PurchaseStep.Ordered, "Ordered"));

        var receiving = new ReceivingState(new StockRepository(factory), new PurchaseRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await receiving.LoadCommand.ExecuteAsync();
        receiving.Against = receiving.PurchasesToReceive.Single();
        (receiving.Supplier, receiving.Lines.Single().Material?.Name, receiving.Lines.Single().Grams).Should().Be(("Golden Mills", "Flour", 75000m));
        receiving.Location = receiving.Locations.Single(l => l.Id == warehouse);
        receiving.ReceivedBy = "Pia Santos";
        receiving.Lines[0].Lot = "GM-1101";
        receiving.Lines[0].Expiry = new DateOnly(2027, 3, 1);
        await receiving.ReceiveCommand.ExecuteAsync();

        (receiving.SuccessMessage, receiving.PurchasesToReceive.Count).Should().Be(("RR-2026-0001 was received into Warehouse.", 0));
        receiving.Against.Should().BeNull();
        await purchases.LoadCommand.ExecuteAsync();
        PurchasesState.StepText(purchases.Selected!).Should().Be("Received");
    });

    /// <summary>The stock's places and people, Uma Lim in Upper Management, and MRQ-2026-0001 short 60 kg of flour; returns the Warehouse.</summary>
    private async Task<int> SetUpAsync()
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        await using var dbContext = CreateDbContext();
        var plan = new SavedPlan { Name = "Saturday", SavedAt = Now, MakeOn = new DateOnly(2026, 12, 5), ScheduleNumber = "PS-2026-0001" };
        dbContext.SavedPlans.Add(plan);
        await dbContext.SaveChangesAsync(Cancellation);
        dbContext.MaterialRequirements.Add(new MaterialRequirement
        {
            Number = "MRQ-2026-0001", SavedPlanId = plan.Id, ScheduleNumber = "PS-2026-0001", ProductionDay = new DateOnly(2026, 12, 5), ComputedBy = "Ana Reyes", ComputedAt = Now,
            Lines = [new MaterialRequirementLine { RmsMaterialId = 1, MaterialName = "Flour", Kits = "Main", RequiredGrams = 60000m, PreWeighCounted = 0m, PrimaryCounted = 0m }],
        });
        await dbContext.SaveChangesAsync(Cancellation);
        return warehouse;
    }
}
