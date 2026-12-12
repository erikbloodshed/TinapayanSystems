using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>
/// The Material Requisition &amp; Transfer and the usage posted: a slip issued for an approved schedule, released earliest
/// expiry first, counted in short (the rest back on primary storage's card); a Batch Sheet's kit taken off pre-weigh's card.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    [Test]
    public async Task A_slip_is_released_earliest_expiry_first_and_counted_in_with_what_didnt_come_put_back()
    {
        var (warehouse, planId) = await SetUpAsync();
        var repository = new RequisitionRepository(CreateDbContextFactory());

        var issued = await repository.IssueAsync(planId, " Morning ", "Ana Reyes", Now, Cancellation);
        var again = () => repository.IssueAsync(planId, null, "Ana Reyes", Now, Cancellation);
        await repository.ReleaseAsync(issued.Id, issued.Version, "Pia Santos", Now, Cancellation);
        var released = (await repository.GetAllAsync(Cancellation)).Single();
        var stale = () => repository.ReleaseAsync(issued.Id, issued.Version, "Pia Santos", Now, Cancellation);
        await repository.CountInAsync(
            released.Id, released.Version, released.Releases.ToDictionary(r => r.Id, r => (decimal?)(r.Lot == "GM-3" ? 22000m : r.ReleasedGrams)), "Dana Go", Now, Cancellation);

        (issued.Number, issued.Shift, issued.SheetNumbers).Should().Be(("MRS-2026-0001", "Morning", "BS-2026-0001"));
        issued.Lines.Select(l => (l.FromPreWeighGrams, l.ToTransferGrams)).Should().Equal((12000m, 48000m));
        (await again.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 has its requisition for this revision already.");
        released.Releases.Select(r => (r.LocationName, r.Lot, r.ReleasedGrams)).Should().Equal(("Warehouse", "GM-2", 25000m), ("Warehouse", "GM-3", 23000m));
        await stale.Should().ThrowAsync<BusinessRuleException>();
        var lots = await new StockRepository(CreateDbContextFactory()).GetLotsAsync(Cancellation);
        lots.Select(l => (l.LocationName, l.Lot, l.Grams)).Should().BeEquivalentTo(
        [
            ("Warehouse", "GM-1", 25000m),
            ("Pre-weigh", "GM-2", 25000m),
            ("Pre-weigh", "GM-3", 22000m),
            ("Warehouse", "GM-3", 3000m),
            ("Pre-weigh", "P-1", 12000m),
        ]);
        RequisitionRules.StepOf((await repository.GetAllAsync(Cancellation)).Single()).Should().Be(RequisitionStep.Done);
        var back = (await new StockRepository(CreateDbContextFactory()).GetCardAsync(1, warehouse, Cancellation))[^1];
        (back.Kind, back.Quantity, back.Reference).Should().Be((StockMovementKind.TransferIn, 1000m, "MRS-2026-0001"));
    }

    [Test]
    public async Task A_slip_is_refused_before_the_schedule_is_approved_and_when_primary_storage_is_short()
    {
        var (_, planId) = await SetUpAsync(approved: false);
        var repository = new RequisitionRepository(CreateDbContextFactory());

        var unapproved = () => repository.IssueAsync(planId, null, "Ana Reyes", Now, Cancellation);
        (await unapproved.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 isn't approved*");

        await using (var dbContext = CreateDbContext())
        {
            var plan = await dbContext.SavedPlans.SingleAsync(p => p.Id == planId, Cancellation);
            (plan.ApprovedBy, plan.ApprovedAt) = ("Ben Cruz", Now);
            var line = await dbContext.MaterialRequirementLines.SingleAsync(Cancellation);
            line.RequiredGrams = 200000m;
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var issued = await repository.IssueAsync(planId, null, "Ana Reyes", Now, Cancellation);
        var short_ = () => repository.ReleaseAsync(issued.Id, issued.Version, "Pia Santos", Now, Cancellation);
        (await short_.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Primary storage hasn't enough in date on the production day of Flour*");
    }

    [Test]
    public async Task A_kits_use_is_posted_once_by_lot_and_the_kit_is_kept_as_it_was_after()
    {
        await SetUpAsync();
        var (sheetId, packId) = await WeighedKitAsync(("P-1", 1010m), ("P-1", 990m));
        var stock = new StockRepository(CreateDbContextFactory());

        (await stock.GetUsageToPostAsync(Cancellation)).Select(u => (u.SheetNumber, u.Kit, u.Lot, u.Grams)).Should().Equal(("BS-2026-0001", "Dry", "P-1", 1010m), ("BS-2026-0001", "Dry", "P-1", 990m));
        var notStorekeeper = () => stock.PostUsageAsync(sheetId, "Pia Santos", Now, Cancellation);
        await notStorekeeper.Should().ThrowAsync<BusinessRuleException>();
        await stock.PostUsageAsync(sheetId, "Dana Go", Now, Cancellation);
        var twice = () => stock.PostUsageAsync(sheetId, "Dana Go", Now, Cancellation);
        await using var dbContext = CreateDbContext();
        var sheet = await dbContext.BatchSheets.AsNoTracking().SingleAsync(s => s.Id == sheetId, Cancellation);
        var recordAgain = () => new BatchSheetRepository(CreateDbContextFactory()).RecordAsync(sheetId, sheet.Version, packId, "Dana Go", [], Cancellation);

        (await stock.GetUsageToPostAsync(Cancellation)).Should().BeEmpty();
        (await twice.Should().ThrowAsync<BusinessRuleException>()).WithMessage("That sheet has nothing left to post*");
        (await stock.GetLotsAsync(Cancellation)).Single(l => l.Lot == "P-1").Grams.Should().Be(10000m);
        (await recordAgain.Should().ThrowAsync<BusinessRuleException>()).WithMessage("BS-2026-0001's Dry kit is posted to pre-weigh's stock cards already*");
    }

    [Test]
    public async Task Usage_of_a_lot_pre_weighs_card_hasnt_got_is_refused_whole()
    {
        await SetUpAsync();
        var (sheetId, _) = await WeighedKitAsync(("P-1", 1000m), ("NOT-ON-CARD", 500m));
        var stock = new StockRepository(CreateDbContextFactory());

        var refused = () => stock.PostUsageAsync(sheetId, "Dana Go", Now, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Pre-weigh's card has 0 g of Flour, lot NOT-ON-CARD*");
        (await stock.GetLotsAsync(Cancellation)).Single(l => l.Lot == "P-1").Grams.Should().Be(12000m, "nothing is posted when one line is refused");
    }

    /// <summary>
    /// The stock's places and people with Ana Reyes to plan; PS-2026-0001 for Saturday (approved, or not) with its Batch
    /// Sheet BS-2026-0001 and its requirement of 60 kg of flour; 12 kg of flour in pre-weigh (P-1), and three lots in the
    /// Warehouse: GM-1 expiring before Saturday, GM-2 on the 10th, GM-3 next year. Returns the Warehouse and the schedule.
    /// </summary>
    private async Task<(int Warehouse, int PlanId)> SetUpAsync(bool approved = true)
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        int planId;
        await using (var dbContext = CreateDbContext())
        {
            var plan = new SavedPlan { Name = "Saturday", SavedAt = Now, MakeOn = Saturday, ScheduleNumber = "PS-2026-0001", Revision = 1, PreparedBy = "Ana Reyes", ApprovedBy = approved ? "Ben Cruz" : null, ApprovedAt = approved ? Now : null };
            dbContext.SavedPlans.Add(plan);
            await dbContext.SaveChangesAsync(Cancellation);
            planId = plan.Id;
            dbContext.BatchSheets.Add(new BatchSheet { Number = "BS-2026-0001", SavedPlanId = plan.Id, ScheduleRevision = 1, MixName = "Pandesal Dough", BatchNumber = 1, BatchCount = 1, IssuedAt = Now });
            dbContext.MaterialRequirements.Add(new MaterialRequirement
            {
                Number = "MRQ-2026-0001", SavedPlanId = plan.Id, ScheduleNumber = "PS-2026-0001", ScheduleRevision = 1, ProductionDay = Saturday, ComputedBy = "Ana Reyes", ComputedAt = Now,
                Lines = [new MaterialRequirementLine { RmsMaterialId = 1, MaterialName = "Flour", Kits = "Dry", RequiredGrams = 60000m }],
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var stock = new StockRepository(CreateDbContextFactory());
        await stock.ReceiveAsync(Delivery(StockLocation.PreWeighId, "Dana Go", ("P-1", 12000m, new DateOnly(2027, 1, 1))), Cancellation);
        await stock.ReceiveAsync(
            Delivery(warehouse, "Pia Santos", ("GM-1", 25000m, new DateOnly(2026, 12, 4)), ("GM-2", 25000m, new DateOnly(2026, 12, 10)), ("GM-3", 25000m, new DateOnly(2027, 3, 1))),
            Cancellation);
        return (warehouse, planId);
    }

    private static StockReceipt Delivery(int locationId, string by, params (string Lot, decimal Grams, DateOnly Expiry)[] lots) => new()
    {
        ReceivedAt = Now, LocationId = locationId, Supplier = "Golden Mills", ReceivedBy = by,
        Lines = [.. lots.Select(l => new StockReceiptLine { RmsMaterialId = 1, Quantity = l.Grams, Lot = l.Lot, Expiry = l.Expiry })],
    };

    /// <summary>BS-2026-0001's Dry kit, recorded by Dana Go: a line of flour for each lot and grams given. Returns the sheet and the kit.</summary>
    private async Task<(int SheetId, int PackId)> WeighedKitAsync(params (string Lot, decimal Grams)[] lines)
    {
        await using var dbContext = CreateDbContext();
        var sheet = await dbContext.BatchSheets.SingleAsync(Cancellation);
        var pack = new Pack
        {
            BatchSheetId = sheet.Id, MixName = "Pandesal Dough", RoleName = "Dough", BatchNumber = 1, GroupName = "Dry", TotalGrams = lines.Sum(l => l.Grams),
            PreparedAt = Now, Status = PackStatus.OnHand, WeighedBy = "Dana Go",
            Lines = [.. lines.Select((l, i) => new PackLine
            {
                SortOrder = i, RmsIngredientId = 1, IngredientName = "Flour", Grams = 1000m, ActualGrams = l.Grams, Lot = l.Lot, Expiry = new DateOnly(2027, 1, 1),
            })],
        };
        dbContext.PrepSessions.Add(new PrepSession { PreparedAt = Now, Source = PrepSource.Schedule, SourceDescription = "PS-2026-0001 Batch Sheets", Packs = [pack] });
        await dbContext.SaveChangesAsync(Cancellation);
        return (sheet.Id, pack.Id);
    }
}
