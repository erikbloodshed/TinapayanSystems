using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class RequisitionRulesTests
{
    private static readonly DateOnly Saturday = new(2026, 12, 5);
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    private static MaterialRequisition Slip(decimal toTransfer, int id = 1, MmsRequisitionStatus? status = null) => new()
    {
        Id = id, SavedPlanId = 5, ScheduleNumber = "PS-2026-0001", ProductionDay = Saturday, RequestedBy = "Ana Reyes", RequestedAt = Now, WarehouseStatus = status?.ToString(),
        Lines = [new MaterialRequisitionLine { RmsMaterialId = 1, MaterialName = "Flour", NeededGrams = toTransfer + 1000m, FromPreWeighGrams = 1000m, ToTransferGrams = toTransfer }],
    };

    private static MmsRequisition Said(MmsRequisitionStatus status, params MmsLot[] released) =>
        new(Guid.Empty, "MRS-2026-0007", status, null, "Warehouse Officer", Now, [], released);

    private static MmsLot Lot(int line, string lot, decimal grams, DateOnly? expiry) => new(line, "MIS-2026-0001", new DateOnly(2026, 12, 2), 1, "Flour", lot, expiry, "Main Store", grams);

    [Test]
    public void Pre_weigh_covers_what_it_can_and_the_rest_is_transferred()
    {
        var requirement = new MaterialRequirement
        {
            Lines =
            [
                new() { RmsMaterialId = 1, MaterialName = "Flour", Kits = "Dry", RequiredGrams = 60000m },
                new() { RmsMaterialId = 2, MaterialName = "Eggs", Kits = "Wet", RequiredGrams = 3000m },
            ],
        };

        var lines = RequisitionRules.Lines(requirement, new Dictionary<int, decimal> { [1] = 12000m, [2] = 5000m });

        lines.Select(l => (l.MaterialName, l.NeededGrams, l.FromPreWeighGrams, l.ToTransferGrams)).Should().Equal(
            ("Flour", 60000m, 12000m, 48000m),
            ("Eggs", 3000m, 3000m, 0m));
    }

    [Test]
    public void Only_whats_to_come_from_the_warehouse_is_asked_for_with_who_asks_and_what_for()
    {
        var slip = Slip(48000m);
        slip.Shift = "Morning";
        slip.SheetNumbers = "BS-2026-0001";
        slip.Lines.Add(new MaterialRequisitionLine { RmsMaterialId = 2, MaterialName = "Eggs", NeededGrams = 3000m, FromPreWeighGrams = 3000m });

        var request = RequisitionRules.RequestFor(slip);

        (request.RequestedOn, request.NeededOn, request.RequestedBy, request.Remarks).Should().Be(
            (new DateOnly(2026, 12, 1), Saturday, "Ana Reyes", "For PS-2026-0001, Morning, BS-2026-0001."));
        request.Lines.Should().Equal(new MmsLine(1, "Flour", "g", 48000m));
    }

    [Test]
    [Arguments(null, RequisitionStep.ToSend)]
    [Arguments(MmsRequisitionStatus.Submitted, RequisitionStep.ToApprove)]
    [Arguments(MmsRequisitionStatus.Approved, RequisitionStep.ToRelease)]
    [Arguments(MmsRequisitionStatus.PartlyReleased, RequisitionStep.ToRelease)]
    [Arguments(MmsRequisitionStatus.Rejected, RequisitionStep.Rejected)]
    [Arguments(MmsRequisitionStatus.Cancelled, RequisitionStep.Cancelled)]
    [Arguments(MmsRequisitionStatus.ClosedShort, RequisitionStep.Done)]
    [Arguments(MmsRequisitionStatus.Released, RequisitionStep.Done)]
    public void Its_step_is_where_the_warehouse_has_it(MmsRequisitionStatus? status, RequisitionStep step)
    {
        RequisitionRules.StepOf(Slip(1000m, status: status)).Should().Be(step);
        RequisitionRules.StepOf(Slip(0m, status: status)).Should().Be(RequisitionStep.Done, "pre-weigh covers it all");
    }

    [Test]
    public void A_released_lot_is_counted_in_first_and_each_is_taken_once()
    {
        var slip = Slip(1000m);

        RequisitionRules.Take(slip, Said(MmsRequisitionStatus.PartlyReleased, Lot(7, "GM-2", 600m, new DateOnly(2027, 1, 1))), Now);
        RequisitionRules.StepOf(slip).Should().Be(RequisitionStep.ToCountIn);
        (slip.Releases[0].CountedInGrams, slip.Releases[0].CountedInAt) = (500m, Now);
        RequisitionRules.StepOf(slip).Should().Be(RequisitionStep.ToRelease, "the warehouse has 400 g to release yet");
        RequisitionRules.Take(slip, Said(MmsRequisitionStatus.Released, Lot(7, "GM-2", 600m, new DateOnly(2027, 1, 1)), Lot(9, "GM-3", 400m, null)), Now.AddHours(1));

        (slip.Number, slip.DecidedBy, slip.WarehouseReadAt).Should().Be(("MRS-2026-0007", "Warehouse Officer", Now.AddHours(1)));
        slip.Releases.Select(r => (r.Lot, r.Expiry, r.CountedInGrams)).Should().Equal(("GM-2", new DateOnly(2027, 1, 1), 500m), ("GM-3", StockMovement.NoExpiry, null));
        RequisitionRules.ToCountIn(slip).Select(r => r.Lot).Should().Equal("GM-3");
    }

    [Test]
    public void One_another_took_the_place_of_is_replaced_until_something_is_released_against_it()
    {
        var (unsent, waiting, rejected, cancelled, other) = (
            Slip(1000m, 1), Slip(1000m, 2, MmsRequisitionStatus.Submitted), Slip(1000m, 3, MmsRequisitionStatus.Rejected), Slip(1000m, 4, MmsRequisitionStatus.Cancelled), Slip(1000m, 5, MmsRequisitionStatus.Approved));
        other.SavedPlanId = 6;
        var latest = Slip(1000m, 6);
        MaterialRequisition[] all = [latest, other, cancelled, rejected, waiting, unsent];

        all.Where(r => RequisitionRules.IsReplaced(r, all)).Should().Equal(rejected, waiting, unsent);
        waiting.Releases.Add(new MaterialRequisitionRelease());
        RequisitionRules.IsReplaced(waiting, all).Should().BeFalse("its lots are counted in");
    }

    [Test]
    public void A_slip_is_issued_for_an_approved_schedule_and_its_lots_counted_in_up_to_what_was_released()
    {
        var plan = new SavedPlan { Name = "Saturday", ScheduleNumber = "PS-2026-0001", Revision = 1 };
        FluentActions.Invoking(() => RequisitionRules.EnsureCanIssue(plan, new MaterialRequirement()))
            .Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 isn't approved*");
        plan.ApprovedAt = new DateTime(2026, 12, 1);
        FluentActions.Invoking(() => RequisitionRules.EnsureCanIssue(plan, null))
            .Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 has no Material Requirement for revision 1*");

        MaterialRequisitionRelease[] arrived = [new() { Id = 7, MaterialName = "Flour", Lot = "GM-2", ReleasedGrams = 1000m }];
        RequisitionRules.EnsureCountedIn(arrived, new Dictionary<int, decimal?> { [7] = 900m });
        FluentActions.Invoking(() => RequisitionRules.EnsureCountedIn(arrived, new Dictionary<int, decimal?> { [7] = 1001m })).Should().Throw<BusinessRuleException>();
        FluentActions.Invoking(() => RequisitionRules.EnsureCountedIn(arrived, new Dictionary<int, decimal?> { [7] = null })).Should().Throw<BusinessRuleException>();
        RequisitionRules.SheetsText(["BS-2026-0001", "BS-2026-0002", "BS-2026-0003"]).Should().Be("BS-2026-0001 to BS-2026-0003");
        RequisitionRules.TidyShift("  ").Should().BeNull();
    }
}
