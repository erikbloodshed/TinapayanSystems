using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Stock;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Stock;

/// <summary>
/// Stock → Requisitions and Usage: a slip issued for an approved schedule and sent, approved and released by the warehouse, counted
/// in a little short; what shows while the warehouse can't be reached; then a Batch Sheet's recorded kit posted off pre-weigh's card.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);
    private readonly FakeWarehouse _warehouse = new();

    [Test]
    public Task A_slip_is_issued_sent_and_counted_in_then_a_kits_use_posted() => UiThread.RunAsync(async () =>
    {
        await AddScheduleToIssueAsync();
        var factory = CreateDbContextFactory();
        var state = await LoadedAsync();

        state.ScheduleToIssue = state.SchedulesToIssue.Single();
        state.Shift = "Morning";
        state.RequestedBy = "Ana Reyes";
        await state.IssueCommand.ExecuteAsync();
        state.SuccessMessage.Should().Be("MRS-2026-0001 was sent to the warehouse for PS-2026-0001: 1 material. It waits for approval in TinapayanMMS.");
        (state.Step, state.SchedulesToIssue.Count).Should().Be((RequisitionStep.ToApprove, 0));

        var id = state.Selected!.SourceId;
        _warehouse.Decide(id);
        _warehouse.Release(id, 1, "GM-2", new DateOnly(2026, 12, 10), 25000m, isLast: false);
        _warehouse.Release(id, 1, "GM-3", null, 23000m);
        await RefreshAsync(state);
        state.Releases.Select(r => (r.Release.Lot, r.ExpiryText, r.ReleasedText, r.CountedIn)).Should().Equal(("GM-2", "10 Dec 2026", "25,000", 25000m), ("GM-3", "No expiry", "23,000", 23000m));

        state.Releases[1].CountedIn = 22500m;
        await RefreshAsync(state);
        state.Releases[1].CountedIn.Should().Be(22500m, "a count being typed stays as MMS is asked again");
        state.CountedInBy = "Dana Go";
        await state.CountInCommand.ExecuteAsync();
        state.SuccessMessage.Should().Be("MRS-2026-0001 was counted in at pre-weigh; 1 lot short, which the warehouse has been told of.");
        (state.Step, _warehouse.Returns.Single().Lines.Single().Quantity).Should().Be((RequisitionStep.Done, 500m));
        state.Releases.Select(r => r.CountedInText).Should().Equal("Dana Go", "Dana Go: short, with the warehouse to look into");

        await WeighedKitAsync();
        var usage = new UsageState(new StockRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await usage.LoadCommand.ExecuteAsync();
        var sheet = usage.Sheets.Single();
        sheet.Lines.Select(l => (l.Kit, l.MaterialName, UsageSheet.LotText(l), UsageSheet.GramsText(l))).Should().Equal(("Dry", "Flour", "GM-2 · 10 Dec 2026", "1,010"));
        await usage.PostAsync(sheet);
        usage.ErrorMessage.Should().Be("Select the Storekeeper who posts it.");
        usage.PostedBy = "Dana Go";
        await usage.PostAsync(sheet);

        (usage.SuccessMessage, usage.Sheets.Count).Should().Be(("BS-2026-0001's use was posted to pre-weigh's stock cards.", 0));
        (await new StockRepository(factory).GetLotsAsync(Cancellation)).Single(l => l.Lot == "GM-2").Grams.Should().Be(23990m);
    });

    [Test]
    public Task A_server_thats_off_is_said_and_the_slip_sent_again_once_its_back() => UiThread.RunAsync(async () =>
    {
        await AddScheduleToIssueAsync();
        _warehouse.Trouble = new MmsUnavailableException("MMS Server is off.");
        var state = await LoadedAsync();
        state.ScheduleToIssue = state.SchedulesToIssue.Single();
        state.RequestedBy = "Ana Reyes";

        await state.IssueCommand.ExecuteAsync();

        state.ErrorMessage.Should().Contain("the warehouse does not have it yet. MMS Server is off.");
        state.Step.Should().Be(RequisitionStep.ToSend);
        _warehouse.Trouble = null;
        await state.SendCommand.ExecuteAsync();
        (state.Step, state.Selected!.Number).Should().Be((RequisitionStep.ToApprove, "MRS-2026-0001"));

        _warehouse.Trouble = new MmsUnavailableException("MMS Server is off.");
        await RefreshAsync(state);
        (state.Trouble, state.Step).Should().Be(("MMS Server is off.", RequisitionStep.ToApprove), "what shows is as MMS last said");
    });

    [Test]
    public Task One_nothing_is_released_against_is_cancelled_with_its_reason_and_one_rejected_says_why() => UiThread.RunAsync(async () =>
    {
        await AddScheduleToIssueAsync();
        var state = await LoadedAsync();
        using var answers = state.AskText.RegisterHandler(context => context.SetOutput("Not baking on Saturday"));
        (state.ScheduleToIssue, state.RequestedBy) = (state.SchedulesToIssue.Single(), "Ana Reyes");
        await state.IssueCommand.ExecuteAsync();

        await state.CancelCommand.ExecuteAsync();
        (state.Step, _warehouse.Filed.Single().Reason, state.SchedulesToIssue.Count).Should().Be((RequisitionStep.Cancelled, "Not baking on Saturday", 1));

        state.ScheduleToIssue = state.SchedulesToIssue.Single();
        await state.IssueCommand.ExecuteAsync();
        _warehouse.Decide(state.Selected!.SourceId, rejectedWhy: "Ask for less.");
        await RefreshAsync(state);
        RequisitionsState.StepNote(state.Selected!).Should().StartWith("Rejected in TinapayanMMS by Warehouse Officer. Ask for less.");
    });

    [Test]
    [Arguments(MmsRequisitionStatus.Released, "Released by the warehouse.")]
    [Arguments(MmsRequisitionStatus.PartlyReleased, "Partly released by the warehouse.")]
    [Arguments(MmsRequisitionStatus.ClosedShort, "Closed short in TinapayanMMS: the rest will not be released. Out of sugar.")]
    public void A_slip_to_count_in_says_whether_all_of_it_was_released(MmsRequisitionStatus status, string note)
    {
        var slip = new MaterialRequisition
        {
            WarehouseStatus = status.ToString(),
            WarehouseReason = status == MmsRequisitionStatus.ClosedShort ? "Out of sugar." : null,
            Lines = [new MaterialRequisitionLine { MaterialName = "Flour", ToTransferGrams = 1000m }],
            Releases = [new MaterialRequisitionRelease { MaterialName = "Flour", ReleasedGrams = 600m }],
        };

        (RequisitionRules.StepOf(slip), RequisitionsState.StepNote(slip)).Should().Be((RequisitionStep.ToCountIn, note));
    }

    private async Task<RequisitionsState> LoadedAsync()
    {
        var factory = CreateDbContextFactory();
        var state = new RequisitionsState(
            new WarehouseRequisitions(new RequisitionRepository(factory), _warehouse, new TestClock(Now)), new SavedPlanRepository(factory), new MaterialRequirementRepository(factory),
            new StaffRepository(factory), new LoggerConfiguration().CreateLogger());
        await RefreshAsync(state);
        return state;
    }

    /// <summary>Loads the screen and waits for MMS's answer, which comes after what's kept here shows.</summary>
    private static async Task RefreshAsync(RequisitionsState state)
    {
        await state.LoadCommand.ExecuteAsync();
        await state.WhenIdleAsync();
    }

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
