using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Mms;

/// <summary>Production's requisitions between here and the warehouse, stood in for by FakeWarehouse: each answer, and none.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class WarehouseRequisitionsTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);
    private static readonly MmsUnavailableException Off = new("Couldn't reach MMS Server.");
    private readonly FakeWarehouse _warehouse = new();

    private WarehouseRequisitions Service => new(new RequisitionRepository(CreateDbContextFactory()), _warehouse, new TestClock(Now));

    private Task<(MaterialRequisition Slip, string? NotSent)> IssueAsync(int planId) => Service.IssueAsync(planId, null, "Ana Reyes", Cancellation);

    private async Task<MaterialRequisition> LatestAsync() => (await Service.GetAllAsync(Cancellation))[0];

    [Test]
    public async Task A_slip_is_sent_for_what_pre_weigh_hasnt_got_and_takes_the_warehouses_number()
    {
        var (slip, notSent) = await IssueAsync(await AddScheduleToIssueAsync());

        notSent.Should().BeNull();
        _warehouse.Requests.Single().Lines.Should().Equal(new MmsLine(1, "Flour", "g", 48000m));
        var kept = await LatestAsync();
        (kept.Id, kept.Number, RequisitionRules.StepOf(kept)).Should().Be((slip.Id, "MRS-2026-0001", RequisitionStep.ToApprove));
    }

    [Test]
    public async Task One_that_pre_weigh_covers_is_done_without_the_warehouse()
    {
        var planId = await AddScheduleToIssueAsync();
        await AddLotAsync("P-2", 48000m, new DateOnly(2027, 1, 1));
        _warehouse.Trouble = Off;

        var (_, notSent) = await IssueAsync(planId);

        notSent.Should().BeNull();
        RequisitionRules.StepOf(await LatestAsync()).Should().Be(RequisitionStep.Done);
    }

    [Test]
    public async Task A_server_thats_off_leaves_the_slip_to_send_again()
    {
        var planId = await AddScheduleToIssueAsync();
        _warehouse.Trouble = Off;

        var (slip, notSent) = await IssueAsync(planId);

        notSent.Should().Be(Off.Message);
        RequisitionRules.StepOf(await LatestAsync()).Should().Be(RequisitionStep.ToSend);
        _warehouse.Trouble = null;
        (await Service.SendAsync(slip, Cancellation)).Should().BeNull();
        (await LatestAsync()).Number.Should().Be("MRS-2026-0001");
    }

    [Test]
    public async Task An_answer_lost_on_its_way_files_it_once_however_often_its_sent()
    {
        var planId = await AddScheduleToIssueAsync();
        _warehouse.LosesTheAnswer = true;

        var (slip, notSent) = await IssueAsync(planId);
        var again = await Service.SendAsync(slip, Cancellation);

        (notSent is null, again).Should().Be((false, null));
        _warehouse.Filed.Should().ContainSingle().Which.SourceId.Should().Be(slip.SourceId);
    }

    [Test]
    public async Task One_the_warehouse_refuses_is_gone_here_with_its_reason_told()
    {
        var planId = await AddScheduleToIssueAsync();
        _warehouse.Trouble = new BusinessRuleException("MMS has no item in use for Flour.");

        var refused = () => IssueAsync(planId);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("MMS has no item in use for Flour.");
        (await Service.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task Issuing_a_revision_twice_is_refused_and_leaves_the_one_there_is_standing()
    {
        var planId = await AddScheduleToIssueAsync();
        await IssueAsync(planId);

        var again = () => IssueAsync(planId);

        (await again.Should().ThrowAsync<BusinessRuleException>()).WithMessage("*already.");
        _warehouse.Filed.Single().Status.Should().Be(MmsRequisitionStatus.Submitted);
    }

    [Test]
    public async Task A_revised_schedules_slip_cancels_the_earlier_one_in_the_warehouse()
    {
        var planId = await AddScheduleToIssueAsync();
        await IssueAsync(planId);
        await ReviseScheduleAsync(planId);

        await IssueAsync(planId);

        _warehouse.Filed.Select(f => f.Status).Should().BeEquivalentTo([MmsRequisitionStatus.Cancelled, MmsRequisitionStatus.Submitted]);
        (await Service.GetAllAsync(Cancellation)).Select(RequisitionRules.StepOf).Should().Equal(RequisitionStep.ToApprove, RequisitionStep.Cancelled);
    }

    [Test]
    public async Task A_replaced_one_is_cancelled_later_when_the_server_was_off()
    {
        var planId = await AddScheduleToIssueAsync();
        await IssueAsync(planId);
        await ReviseScheduleAsync(planId);
        await AddLotAsync("P-2", 48000m, new DateOnly(2027, 1, 1));
        _warehouse.Trouble = Off;

        var (_, notSent) = await IssueAsync(planId);
        _warehouse.Filed.Single().Status.Should().Be(MmsRequisitionStatus.Submitted);
        _warehouse.Trouble = null;
        (await Service.RefreshAsync(Cancellation)).Should().BeNull();

        notSent.Should().Be(Off.Message, "the new one asks for nothing, but the warehouse still has the old one to cancel");
        _warehouse.Filed.Single().Status.Should().Be(MmsRequisitionStatus.Cancelled);
    }

    [Test]
    public async Task A_replaced_one_that_never_reached_the_warehouse_is_dropped_and_one_whose_answer_was_lost_cancelled()
    {
        var planId = await AddScheduleToIssueAsync();
        _warehouse.Trouble = Off;
        await IssueAsync(planId);
        await ReviseScheduleAsync(planId);
        (_warehouse.Trouble, _warehouse.LosesTheAnswer) = (null, true);

        await IssueAsync(planId);
        (await Service.GetAllAsync(Cancellation)).Should().ContainSingle("the first never reached the warehouse").Which.WarehouseStatus.Should().BeNull();
        await ReviseScheduleAsync(planId);
        await IssueAsync(planId);

        _warehouse.Filed.Select(f => f.Status).Should().BeEquivalentTo([MmsRequisitionStatus.Cancelled, MmsRequisitionStatus.Submitted]);
        (await Service.GetAllAsync(Cancellation)).Select(RequisitionRules.StepOf).Should().Equal(RequisitionStep.ToApprove, RequisitionStep.Cancelled);
    }

    [Test]
    public async Task An_earlier_one_released_against_meanwhile_stands_and_its_lots_are_counted_in()
    {
        var planId = await AddScheduleToIssueAsync();
        var (first, _) = await IssueAsync(planId);
        _warehouse.Decide(first.SourceId);
        _warehouse.Release(first.SourceId, 1, "GM-1", new DateOnly(2027, 1, 1), 48000m);
        await ReviseScheduleAsync(planId);

        await IssueAsync(planId);

        (await Service.GetAllAsync(Cancellation)).Select(RequisitionRules.StepOf).Should().Equal(RequisitionStep.ToApprove, RequisitionStep.ToCountIn);
    }

    [Test]
    public async Task A_rejected_one_says_why_and_another_can_be_issued()
    {
        var planId = await AddScheduleToIssueAsync();
        var (first, _) = await IssueAsync(planId);
        _warehouse.Decide(first.SourceId, rejectedWhy: "Ask for less.");
        await Service.RefreshAsync(Cancellation);
        var rejected = await LatestAsync();

        await IssueAsync(planId);

        (RequisitionRules.StepOf(rejected), rejected.WarehouseReason).Should().Be((RequisitionStep.Rejected, "Ask for less."));
        (await LatestAsync()).Number.Should().Be("MRS-2026-0002");
        _warehouse.Filed.Single(f => f.SourceId == first.SourceId).Status.Should().Be(MmsRequisitionStatus.Cancelled, "so it can't be put right and released as well");
    }

    [Test]
    public async Task What_was_short_is_told_once_and_a_later_release_is_counted_in_too()
    {
        var (slip, _) = await IssueAsync(await AddScheduleToIssueAsync());
        _warehouse.Decide(slip.SourceId);
        _warehouse.Release(slip.SourceId, 1, "GM-1", new DateOnly(2027, 1, 1), 25000m, isLast: false);
        await Service.RefreshAsync(Cancellation);
        await CountInAsync(24000m);
        _warehouse.Trouble = Off;
        (await Service.RefreshAsync(Cancellation)).Should().Be(Off.Message);
        _warehouse.Trouble = null;

        await Service.RefreshAsync(Cancellation);
        await Service.RefreshAsync(Cancellation);

        var told = _warehouse.Returns.Single();
        (told.RequisitionSourceId, told.ReportedBy, told.Lines.Single().Quantity).Should().Be((slip.SourceId, "Dana Go", 1000m));
        RequisitionRules.StepOf(await LatestAsync()).Should().Be(RequisitionStep.ToRelease);

        _warehouse.Release(slip.SourceId, 1, "GM-2", null, 23000m);
        await Service.RefreshAsync(Cancellation);
        await CountInAsync(23000m);
        RequisitionRules.StepOf(await LatestAsync()).Should().Be(RequisitionStep.Done);
        (await new StockRepository(CreateDbContextFactory()).GetLotsAsync(Cancellation)).Select(l => (l.Lot, l.Grams)).Should().BeEquivalentTo([("P-1", 12000m), ("GM-1", 24000m), ("GM-2", 23000m)]);
        _warehouse.Returns.Should().ContainSingle();
    }

    [Test]
    public async Task One_the_warehouse_wont_answer_for_doesnt_stop_the_others()
    {
        var planId = await AddScheduleToIssueAsync();
        var (slip, _) = await IssueAsync(planId);
        _warehouse.Decide(slip.SourceId);
        await using (var dbContext = CreateDbContext())
        {
            var other = new SavedPlan { Name = "Sunday", SavedAt = Now, MakeOn = new DateOnly(2026, 12, 6), ScheduleNumber = "PS-2026-0002", Revision = 1 };
            dbContext.SavedPlans.Add(other);
            await dbContext.SaveChangesAsync(Cancellation);
            dbContext.MaterialRequisitions.Add(new MaterialRequisition
            {
                SourceId = Guid.NewGuid(), Number = "MRS-2026-0009", SavedPlanId = other.Id, ScheduleNumber = "PS-2026-0002", ScheduleRevision = 1, ProductionDay = other.MakeOn.Value,
                RequestedBy = "Ana Reyes", RequestedAt = Now.AddHours(1), WarehouseStatus = nameof(MmsRequisitionStatus.Submitted),
                Lines = [new MaterialRequisitionLine { RmsMaterialId = 1, MaterialName = "Flour", NeededGrams = 1m, ToTransferGrams = 1m }],
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var trouble = await Service.RefreshAsync(Cancellation);

        trouble.Should().Be("MRS-2026-0009: MMS has no requisition from this app under that id.");
        (await Service.GetAllAsync(Cancellation)).Select(RequisitionRules.StepOf).Should().Equal(RequisitionStep.ToApprove, RequisitionStep.ToRelease);
    }

    private async Task CountInAsync(decimal grams)
    {
        var slip = await LatestAsync();
        await Service.CountInAsync(slip, RequisitionRules.ToCountIn(slip).ToDictionary(r => r.Id, _ => (decimal?)grams), "Dana Go", Cancellation);
    }
}
