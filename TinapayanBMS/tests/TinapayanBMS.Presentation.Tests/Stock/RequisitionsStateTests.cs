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
/// Stock → Requisitions and Usage: a slip issued for an approved schedule, released, counted in a little short; then a Batch
/// Sheet's recorded kit posted off pre-weigh's card.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    [Test]
    public Task A_slip_is_issued_released_and_counted_in_then_a_kits_use_posted() => UiThread.RunAsync(async () =>
    {
        await SetUpAsync();
        var factory = CreateDbContextFactory();
        var state = new RequisitionsState(
            new RequisitionRepository(factory), new SavedPlanRepository(factory), new MaterialRequirementRepository(factory), new StaffRepository(factory),
            new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();

        state.ScheduleToIssue = state.SchedulesToIssue.Single();
        state.Shift = "Morning";
        state.RequestedBy = "Ana Reyes";
        await state.IssueCommand.ExecuteAsync();
        state.SuccessMessage.Should().Be("MRS-2026-0001 was issued for PS-2026-0001: 1 material to transfer from primary storage.");
        (state.Step, state.SchedulesToIssue.Count).Should().Be((RequisitionStep.ToRelease, 0));

        state.ReleasedBy = "Pia Santos";
        await state.ReleaseCommand.ExecuteAsync();
        state.Releases.Select(r => (r.Release.Lot, r.Release.ReleasedGrams, r.CountedIn)).Should().Equal(("GM-2", 25000m, 25000m), ("GM-3", 23000m, 23000m));

        state.Releases[1].CountedIn = 22500m;
        state.CountedInBy = "Dana Go";
        await state.CountInCommand.ExecuteAsync();
        state.SuccessMessage.Should().Be("MRS-2026-0001 was counted in at pre-weigh; 1 lot short went back onto primary storage's cards.");
        (state.Step, RequisitionsState.StepText(state.Selected!)).Should().Be((RequisitionStep.Done, "Done"));

        await WeighedKitAsync();
        var usage = new UsageState(new StockRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await usage.LoadCommand.ExecuteAsync();
        var sheet = usage.Sheets.Single();
        sheet.Lines.Select(l => (l.Kit, l.MaterialName, UsageSheet.LotText(l), UsageSheet.GramsText(l))).Should().Equal(("Dry", "Flour", "GM-2 · 10 Dec 2026", "1,010"));
        await usage.PostAsync(sheet);
        usage.ErrorMessage.Should().Be("Pick the Storekeeper who posts it.");
        usage.PostedBy = "Dana Go";
        await usage.PostAsync(sheet);

        (usage.SuccessMessage, usage.Sheets.Count).Should().Be(("BS-2026-0001's use was posted to pre-weigh's stock cards.", 0));
        (await new StockRepository(factory).GetLotsAsync(Cancellation)).Single(l => l.Lot == "GM-2" && l.Store == StockStore.PreWeigh).Grams.Should().Be(23990m);
    });

    /// <summary>
    /// The stock's places and people with Ana Reyes to plan; PS-2026-0001 for Saturday, approved, with BS-2026-0001 and its
    /// requirement of 60 kg of flour; 12 kg in pre-weigh, and GM-2 and GM-3 of 25 kg each in the Warehouse.
    /// </summary>
    private async Task SetUpAsync()
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await using (var dbContext = CreateDbContext())
        {
            var plan = new SavedPlan
            {
                Name = "Saturday", SavedAt = Now, MakeOn = Saturday, ScheduleNumber = "PS-2026-0001", Revision = 1, PreparedBy = "Ana Reyes", ApprovedBy = "Ben Cruz", ApprovedAt = Now,
            };
            dbContext.SavedPlans.Add(plan);
            await dbContext.SaveChangesAsync(Cancellation);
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
        await stock.ReceiveAsync(Delivery(warehouse, "Pia Santos", ("GM-2", 25000m, new DateOnly(2026, 12, 10)), ("GM-3", 25000m, new DateOnly(2027, 3, 1))), Cancellation);
    }

    private static StockReceipt Delivery(int locationId, string by, params (string Lot, decimal Grams, DateOnly Expiry)[] lots) => new()
    {
        ReceivedAt = Now, LocationId = locationId, Supplier = "Golden Mills", ReceivedBy = by,
        Lines = [.. lots.Select(l => new StockReceiptLine { RmsMaterialId = 1, Quantity = l.Grams, Lot = l.Lot, Expiry = l.Expiry })],
    };

    /// <summary>BS-2026-0001's Dry kit, recorded by Dana Go: 1,010 g of flour from GM-2, transferred in.</summary>
    private async Task WeighedKitAsync()
    {
        await using var dbContext = CreateDbContext();
        var sheet = dbContext.BatchSheets.Single();
        dbContext.PrepSessions.Add(new PrepSession
        {
            PreparedAt = Now, Source = PrepSource.Schedule, SourceDescription = "PS-2026-0001 Batch Sheets",
            Packs =
            [
                new Pack
                {
                    BatchSheetId = sheet.Id, MixName = "Pandesal Dough", RoleName = "Dough", BatchNumber = 1, GroupName = "Dry", TotalGrams = 1010m, PreparedAt = Now,
                    Status = PackStatus.OnHand, WeighedBy = "Dana Go",
                    Lines = [new PackLine { RmsIngredientId = 1, IngredientName = "Flour", Grams = 1000m, ActualGrams = 1010m, Lot = "GM-2", Expiry = new DateOnly(2026, 12, 10) }],
                },
            ],
        });
        await dbContext.SaveChangesAsync(Cancellation);
    }
}
