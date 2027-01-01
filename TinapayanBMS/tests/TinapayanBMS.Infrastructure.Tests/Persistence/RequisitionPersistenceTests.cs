using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>
/// The Material Requisition &amp; Transfer as it's kept here, and the usage posted: a slip issued for an approved schedule, what
/// the warehouse released counted in; a Batch Sheet's kit taken off pre-weigh's card. Its talk with TinapayanMMS is
/// WarehouseRequisitionsTests'.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    [Test]
    public async Task A_slip_is_issued_once_a_revision_for_an_approved_schedule()
    {
        var planId = await AddScheduleToIssueAsync(approved: false);
        var repository = new RequisitionRepository(CreateDbContextFactory());
        var unapproved = () => repository.IssueAsync(planId, null, "Ana Reyes", Now, Cancellation);
        (await unapproved.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 is not approved*");
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.SavedPlans.ExecuteUpdateAsync(set => set.SetProperty(p => p.ApprovedBy, "Ben Cruz").SetProperty(p => p.ApprovedAt, Now), Cancellation);
        }

        var issued = await repository.IssueAsync(planId, " Morning ", "Ana Reyes", Now, Cancellation);
        var again = () => repository.IssueAsync(planId, null, "Ana Reyes", Now, Cancellation);

        (issued.Number, issued.Shift, issued.SheetNumbers).Should().Be((null, "Morning", "BS-2026-0001"));
        issued.Lines.Select(l => (l.FromPreWeighGrams, l.ToTransferGrams)).Should().Equal((12000m, 48000m));
        (await again.Should().ThrowAsync<BusinessRuleException>()).WithMessage("PS-2026-0001 has its requisition for this revision already.");
    }

    [Test]
    public async Task What_was_released_is_counted_in_onto_pre_weighs_card_and_whats_short_kept_for_the_warehouse()
    {
        var planId = await AddScheduleToIssueAsync();
        var repository = new RequisitionRepository(CreateDbContextFactory());
        var issued = await repository.IssueAsync(planId, null, "Ana Reyes", Now, Cancellation);
        await repository.TakeAsync(issued.Id, Released(issued.SourceId, (1, "GM-2", 25000m, new DateOnly(2026, 12, 10)), (2, "SALT", 23000m, null)), Now, Cancellation);
        var released = (await repository.GetAllAsync(Cancellation)).Single();
        var counts = released.Releases.ToDictionary(r => r.Id, r => (decimal?)(r.Lot == "SALT" ? 22000m : r.ReleasedGrams));

        var officer = () => repository.CountInAsync(released.Id, counts, "Pia Santos", Now, Cancellation);
        await officer.Should().ThrowAsync<BusinessRuleException>();
        await repository.CountInAsync(released.Id, counts, "Dana Go", Now, Cancellation);
        var twice = () => repository.CountInAsync(released.Id, counts, "Dana Go", Now, Cancellation);

        (await twice.Should().ThrowAsync<BusinessRuleException>()).WithMessage("MRS-2026-0001 is done*");
        (await new StockRepository(CreateDbContextFactory()).GetLotsAsync(Cancellation)).Select(l => (l.Lot, l.Expiry, l.Grams)).Should().Equal(
            ("GM-2", new DateOnly(2026, 12, 10), 25000m), ("P-1", new DateOnly(2027, 1, 1), 12000m), ("SALT", StockMovement.NoExpiry, 22000m));
        var arrived = (await new StockRepository(CreateDbContextFactory()).GetCardAsync(1, Cancellation)).Single(m => m.Lot == "SALT");
        (arrived.Kind, arrived.Reference, arrived.Reason, arrived.By).Should().Be((StockMovementKind.TransferIn, "MRS-2026-0001", "From Main Store, MIS-2026-0001", "Dana Go"));
        var counted = (await repository.GetAllAsync(Cancellation)).Single();
        RequisitionRules.StepOf(counted).Should().Be(RequisitionStep.Done);
        RequisitionRules.ReturnsToSend(counted).Single().Missing.Lines.Should().Equal(new MmsReturnLine(2, 1000m));
    }

    [Test]
    public async Task A_count_in_stands_though_the_warehouse_was_asked_again_meanwhile()
    {
        var repository = new RequisitionRepository(CreateDbContextFactory());
        var issued = await repository.IssueAsync(await AddScheduleToIssueAsync(), null, "Ana Reyes", Now, Cancellation);
        await repository.TakeAsync(issued.Id, Released(issued.SourceId, (1, "GM-2", 25000m, new DateOnly(2026, 12, 10))), Now, Cancellation);
        var opened = (await repository.GetAllAsync(Cancellation)).Single();

        await repository.TakeAsync(issued.Id, Released(issued.SourceId, (1, "GM-2", 25000m, new DateOnly(2026, 12, 10))), Now.AddMinutes(1), Cancellation);
        await repository.CountInAsync(opened.Id, new Dictionary<int, decimal?> { [opened.Releases[0].Id] = 25000m }, "Dana Go", Now, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Single().Releases.Single().CountedInGrams.Should().Be(25000m);
    }

    private static MmsRequisition Released(Guid id, params (int Line, string Lot, decimal Grams, DateOnly? Expiry)[] lots) => new(
        id, "MRS-2026-0001", MmsRequisitionStatus.Released, null, "Warehouse Officer", Now, [],
        [.. lots.Select(l => new MmsLot(l.Line, "MIS-2026-0001", new DateOnly(2026, 12, 1), 1, "Flour", l.Lot, l.Expiry, "Main Store", l.Grams))]);

    [Test]
    public async Task A_kits_use_is_posted_once_by_lot_and_the_kit_is_kept_as_it_was_after()
    {
        await AddScheduleToIssueAsync();
        var (sheetId, packId) = await WeighedKitAsync(new DateOnly(2027, 1, 1), ("P-1", 1010m), ("P-1", 990m));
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
        await AddScheduleToIssueAsync();
        var (sheetId, _) = await WeighedKitAsync(new DateOnly(2027, 1, 1), ("P-1", 1000m), ("NOT-ON-CARD", 500m));
        var stock = new StockRepository(CreateDbContextFactory());

        var refused = () => stock.PostUsageAsync(sheetId, "Dana Go", Now, Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Pre-weigh's card has 0 g of Flour, lot NOT-ON-CARD*");
        (await stock.GetLotsAsync(Cancellation)).Single(l => l.Lot == "P-1").Grams.Should().Be(12000m, "nothing is posted when one line is refused");
    }

    [Test]
    public async Task A_lot_with_no_expiry_is_posted_from_a_kit_with_none_and_a_forgotten_expiry_refused()
    {
        await AddScheduleToIssueAsync();
        await AddLotAsync("SALT", 5000m, StockMovement.NoExpiry);
        var (sheetId, _) = await WeighedKitAsync(null, ("SALT", 1000m), ("P-1", 1000m));
        var stock = new StockRepository(CreateDbContextFactory());

        var forgotten = () => stock.PostUsageAsync(sheetId, "Dana Go", Now, Cancellation);
        (await forgotten.Should().ThrowAsync<BusinessRuleException>()).WithMessage("BS-2026-0001's Flour has no lot and expiry*", "P-1 expires, and its kit's line does not say when");
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.PackLines.Where(l => l.Lot == "P-1").ExecuteUpdateAsync(set => set.SetProperty(l => l.Expiry, new DateOnly(2027, 1, 1)), Cancellation);
        }

        await stock.PostUsageAsync(sheetId, "Dana Go", Now, Cancellation);

        (await stock.GetLotsAsync(Cancellation)).Select(l => (l.Lot, l.Grams)).Should().Equal(("P-1", 11000m), ("SALT", 4000m));
    }

    /// <summary>BS-2026-0001's Dry kit, recorded by Dana Go: a line of flour for each lot and grams given. Returns the sheet and the kit.</summary>
    private async Task<(int SheetId, int PackId)> WeighedKitAsync(DateOnly? expiry, params (string Lot, decimal Grams)[] lines)
    {
        await using var dbContext = CreateDbContext();
        var sheet = await dbContext.BatchSheets.SingleAsync(Cancellation);
        var pack = new Pack
        {
            BatchSheetId = sheet.Id, MixName = "Pandesal Dough", RoleName = "Dough", BatchNumber = 1, GroupName = "Dry", TotalGrams = lines.Sum(l => l.Grams),
            PreparedAt = Now, Status = PackStatus.OnHand, WeighedBy = "Dana Go",
            Lines = [.. lines.Select((l, i) => new PackLine
            {
                SortOrder = i, RmsIngredientId = 1, IngredientName = "Flour", Grams = 1000m, ActualGrams = l.Grams, Lot = l.Lot, Expiry = expiry,
            })],
        };
        dbContext.PrepSessions.Add(new PrepSession { PreparedAt = Now, Source = PrepSource.Schedule, SourceDescription = "PS-2026-0001 Batch Sheets", Packs = [pack] });
        await dbContext.SaveChangesAsync(Cancellation);
        return (sheet.Id, pack.Id);
    }
}
