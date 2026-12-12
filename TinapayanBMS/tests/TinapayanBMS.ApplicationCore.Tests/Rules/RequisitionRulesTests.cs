using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class RequisitionRulesTests
{
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    private static StockLot Lot(string location, string lot, int expiryDay, decimal grams, int material = 1) =>
        new(location == "Warehouse" ? 2 : 3, location, StockStore.Primary, material, "Flour", lot, new DateOnly(2026, 12, expiryDay), grams);

    private static MaterialRequisition Slip(decimal toTransfer) => new()
    {
        ProductionDay = Saturday,
        Lines = [new MaterialRequisitionLine { RmsMaterialId = 1, MaterialName = "Flour", NeededGrams = toTransfer + 1000m, FromPreWeighGrams = 1000m, ToTransferGrams = toTransfer }],
    };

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
    public void Lots_are_released_earliest_expiry_first_of_whats_in_date_on_the_day()
    {
        var lots = new[]
        {
            Lot("Warehouse", "GM-3", 31, 25000m),
            Lot("Cold Room", "GM-1", 4, 25000m),
            Lot("Warehouse", "GM-2", 10, 10000m),
            Lot("Cold Room", "GM-4", 20, 25000m),
        };

        var picks = RequisitionRules.Picks(Slip(30000m), lots);

        picks.Select(p => (p.LocationName, p.Lot, p.ReleasedGrams)).Should().Equal([("Warehouse", "GM-2", 10000m), ("Cold Room", "GM-4", 20000m)], "GM-1 expires before Saturday");
        FluentActions.Invoking(() => RequisitionRules.Picks(Slip(80000m), lots))
            .Should().Throw<BusinessRuleException>().WithMessage("Primary storage hasn't enough in date on the production day of Flour (20,000 g short)*");
    }

    [Test]
    public void A_slip_is_issued_for_an_approved_schedule_and_counted_in_up_to_what_was_released()
    {
        var plan = new SavedPlan { Name = "Saturday", ScheduleNumber = "PS-2026-0001", Revision = 1 };
        FluentActions.Invoking(() => RequisitionRules.EnsureCanIssue(plan, new MaterialRequirement()))
            .Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 isn't approved*");
        plan.ApprovedAt = new DateTime(2026, 12, 1);
        FluentActions.Invoking(() => RequisitionRules.EnsureCanIssue(plan, null))
            .Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 has no Material Requirement for revision 1*");

        var slip = Slip(1000m);
        RequisitionRules.StepOf(slip).Should().Be(RequisitionStep.ToRelease);
        RequisitionRules.StepOf(Slip(0m)).Should().Be(RequisitionStep.Done, "pre-weigh covers it all");
        slip.ReleasedAt = new DateTime(2026, 12, 2);
        slip.Releases.Add(new MaterialRequisitionRelease { Id = 7, MaterialName = "Flour", Lot = "GM-2", ReleasedGrams = 1000m });
        RequisitionRules.StepOf(slip).Should().Be(RequisitionStep.ToCountIn);
        RequisitionRules.EnsureCountedIn(slip, new Dictionary<int, decimal?> { [7] = 900m });
        FluentActions.Invoking(() => RequisitionRules.EnsureCountedIn(slip, new Dictionary<int, decimal?> { [7] = 1001m })).Should().Throw<BusinessRuleException>();
        FluentActions.Invoking(() => RequisitionRules.EnsureCountedIn(slip, new Dictionary<int, decimal?> { [7] = null })).Should().Throw<BusinessRuleException>();
        RequisitionRules.SheetsText(["BS-2026-0001", "BS-2026-0002", "BS-2026-0003"]).Should().Be("BS-2026-0001 to BS-2026-0003");
        RequisitionRules.TidyShift("  ").Should().BeNull();
    }
}
