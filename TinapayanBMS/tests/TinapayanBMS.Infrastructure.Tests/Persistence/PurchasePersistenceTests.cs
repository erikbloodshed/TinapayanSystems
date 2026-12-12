using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>Purchases: raised for a requirement, approved, placed (or sent back over the approved price), and received against.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchasePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    private PurchaseRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task A_purchase_is_raised_approved_placed_and_received_against()
    {
        var (warehouse, requirementId) = await SetUpAsync();
        var repository = CreateRepository();

        var number = await repository.RaiseAsync(Flour(requirementId), Cancellation);
        var raised = (await repository.GetAllAsync(Cancellation)).Single().Purchase;
        var receiveEarly = () => Receive(warehouse, raised.Id, 25000m);
        (await receiveEarly.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PO-2026-0001 isn't placed with the supplier yet*");
        var byRaiser = () => repository.DecideAsync(raised.Id, raised.Version, true, null, "Pia Santos", Now, Cancellation);
        await byRaiser.Should().ThrowAsync<BusinessRuleException>();
        await repository.DecideAsync(raised.Id, raised.Version, true, null, "Uma Lim", Now, Cancellation);
        var approved = (await repository.GetAllAsync(Cancellation)).Single().Purchase;
        var placed = await repository.PlaceAsync(approved.Id, approved.Version, 3600m, "Pia Santos", Now, Cancellation);
        await Receive(warehouse, approved.Id, 50000m);

        number.Should().Be("PO-2026-0001");
        (raised.EstimatedCost, raised.Lines.Single().BuyText).Should().Be((3750m, "3 bags"));
        placed.Should().BeTrue();
        var view = (await repository.GetAllAsync(Cancellation)).Single();
        (view.Purchase.ConfirmedCost, view.Purchase.OrderedBy, view.ReceivedOf(1), view.IsReceived).Should().Be((3600m, "Pia Santos", 50000m, false));
        await Receive(warehouse, approved.Id, 25000m);
        (await repository.GetAllAsync(Cancellation)).Single().IsReceived.Should().BeTrue();
        await using var dbContext = CreateDbContext();
        var line = dbContext.MaterialRequirementLines.Single(l => l.MaterialRequirementId == requirementId);
        (line.PurchaseNumber, line.PurchaseNeededBy).Should().Be(("PO-2026-0001", new DateOnly(2026, 12, 4)));
    }

    [Test]
    public async Task A_price_above_what_was_approved_goes_back_to_Upper_Management_and_a_material_is_bought_once()
    {
        var (_, requirementId) = await SetUpAsync();
        var repository = CreateRepository();
        await repository.RaiseAsync(Flour(requirementId), Cancellation);
        var raised = (await repository.GetAllAsync(Cancellation)).Single().Purchase;
        await repository.DecideAsync(raised.Id, raised.Version, true, null, "Uma Lim", Now, Cancellation);
        var approved = (await repository.GetAllAsync(Cancellation)).Single().Purchase;

        var placed = await repository.PlaceAsync(approved.Id, approved.Version, 4000m, "Pia Santos", Now, Cancellation);
        var twice = () => repository.RaiseAsync(Flour(requirementId), Cancellation);

        placed.Should().BeFalse();
        var back = (await repository.GetAllAsync(Cancellation)).Single().Purchase;
        (PurchaseRules.StepOf(back), back.EstimatedCost, back.OrderedAt).Should().Be((PurchaseStep.ToApprove, 4000m, null));
        (await twice.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Flour is on PO-2026-0001 already*");
        var stale = () => repository.DecideAsync(approved.Id, approved.Version, true, null, "Uma Lim", Now, Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    private static Purchase Flour(int requirementId) => new()
    {
        RaisedAt = Now, RaisedBy = "Pia Santos", Supplier = "Golden Mills", NeededBy = new DateOnly(2026, 12, 4), MaterialRequirementId = requirementId,
        Lines = [new PurchaseLine { RmsMaterialId = 1, MaterialName = "Flour", Grams = 75000m, BuyText = "3 bags", EstimatedCost = 3750m }],
    };

    private Task<string> Receive(int warehouse, int purchaseId, decimal grams) =>
        new StockRepository(CreateDbContextFactory()).ReceiveAsync(
            new StockReceipt
            {
                ReceivedAt = Now, LocationId = warehouse, Supplier = "Golden Mills", ReceivedBy = "Pia Santos", PurchaseId = purchaseId,
                Lines = [new StockReceiptLine { RmsMaterialId = 1, Quantity = grams, Lot = $"GM-{grams}", Expiry = new DateOnly(2027, 3, 1) }],
            },
            Cancellation);

    /// <summary>The stock's places and people, Uma Lim in Upper Management, and a requirement short of flour; returns the Warehouse and the requirement.</summary>
    private async Task<(int Warehouse, int RequirementId)> SetUpAsync()
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        await using var dbContext = CreateDbContext();
        var plan = new SavedPlan { Name = "Saturday", SavedAt = Now, MakeOn = new DateOnly(2026, 12, 5), ScheduleNumber = "PS-2026-0001" };
        dbContext.SavedPlans.Add(plan);
        await dbContext.SaveChangesAsync(Cancellation);
        var requirement = new MaterialRequirement
        {
            Number = "MRQ-2026-0001", SavedPlanId = plan.Id, ScheduleNumber = "PS-2026-0001", ProductionDay = new DateOnly(2026, 12, 5), ComputedBy = "Ana Reyes", ComputedAt = Now,
            Lines = [new MaterialRequirementLine { RmsMaterialId = 1, MaterialName = "Flour", Kits = "Main", RequiredGrams = 60000m, PreWeighCounted = 0m, PrimaryCounted = 0m }],
        };
        dbContext.MaterialRequirements.Add(requirement);
        await dbContext.SaveChangesAsync(Cancellation);
        return (warehouse, requirement.Id);
    }
}
