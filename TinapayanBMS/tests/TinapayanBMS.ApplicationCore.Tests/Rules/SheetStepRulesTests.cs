using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class SheetStepRulesTests
{
    private static readonly DateTime At = new(2026, 11, 30, 6, 0, 0);

    [Test]
    public void A_sheet_moves_from_weighing_to_the_line()
    {
        var sheet = new BatchSheet { Number = "BS-2026-0001" };
        var unrecorded = Kit(weighedBy: null, actual: null);
        var recorded = Kit("Dana Go", 1000m);

        SheetStepRules.StepOf(sheet, []).Should().Be(SheetStep.ToWeigh);
        SheetStepRules.StepOf(sheet, [unrecorded]).Should().Be(SheetStep.ToWeigh);
        SheetStepRules.StepOf(sheet, [recorded]).Should().Be(SheetStep.ToCheck);
        SheetStepRules.StepOf(new BatchSheet { CheckPassed = false }, [recorded]).Should().Be(SheetStep.FailedCheck);
        SheetStepRules.StepOf(new BatchSheet { CheckPassed = true }, [recorded]).Should().Be(SheetStep.ToRelease);
        SheetStepRules.StepOf(new BatchSheet { CheckPassed = true, ReleasedAt = At }, [recorded]).Should().Be(SheetStep.ToReceive);
        SheetStepRules.StepOf(new BatchSheet { CheckPassed = true, ReleasedAt = At, ReceivedAt = At }, [recorded]).Should().Be(SheetStep.Received);
        SheetStepRules.StepOf(new BatchSheet { VoidedAt = At }, [recorded]).Should().Be(SheetStep.Voided);
    }

    [Test]
    public void Whoever_weighed_a_kit_doesnt_check_weigh_it()
    {
        var sheet = new BatchSheet { Number = "BS-2026-0001" };
        Pack[] kits = [Kit("Dana Go", 1000m)];

        var self = () => SheetStepRules.EnsureCanCheck(sheet, kits, " dana go ", true, null);
        var other = () => SheetStepRules.EnsureCanCheck(sheet, kits, "Carla Diaz", true, null);

        self.Should().Throw<BusinessRuleException>().WithMessage("dana go weighed one of its kits, so another person check-weighs it*");
        other.Should().NotThrow();
    }

    [Test]
    public void A_check_needs_every_kit_recorded_and_a_failure_says_what_failed()
    {
        var sheet = new BatchSheet { Number = "BS-2026-0001" };

        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [Kit(null, 1000m)], "Carla Diaz", true, null))).Should().Throw<BusinessRuleException>()
            .WithMessage("Every kit of BS-2026-0001 is recorded before it is check-weighed*");
        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [Kit("Dana Go", 1000m)], "Carla Diaz", false, " "))).Should().Throw<BusinessRuleException>()
            .WithMessage("Specify what failed, for the kit's Storekeeper to correct.");
    }

    [Test]
    public void A_release_follows_a_pass_and_a_receipt_follows_the_release()
    {
        ((Action)(() => SheetStepRules.EnsureCanRelease(new BatchSheet { Number = "BS-1", CheckPassed = false }))).Should().Throw<BusinessRuleException>()
            .WithMessage("BS-1 is released once QA has passed its check-weigh.");
        ((Action)(() => SheetStepRules.EnsureCanReceive(new BatchSheet { Number = "BS-1", CheckPassed = true }))).Should().Throw<BusinessRuleException>()
            .WithMessage("BS-1's kits are received once the Production Supervisor has released them.");
        ((Action)(() => SheetStepRules.EnsureCanRecord(new BatchSheet { Number = "BS-1", CheckPassed = true }, []))).Should().Throw<BusinessRuleException>()
            .WithMessage("BS-1 has passed QA's check-weigh, so its kits are kept as they were checked.");
    }

    [Test]
    public void A_pass_is_refused_while_a_line_is_outside_its_tolerance_and_a_failure_still_goes_through()
    {
        var sheet = new BatchSheet { Number = "BS-2026-0001" };
        var within = Kit("Dana Go", 1020m);
        within.Lines[0].TolerancePercent = 2m;
        var outside = Kit("Dana Go", 1021m);
        outside.Lines[0].TolerancePercent = 2m;

        SheetStepRules.IsWithinTolerance(within.Lines[0]).Should().BeTrue("20 g is 2% of 1,000 g");
        SheetStepRules.IsWithinTolerance(outside.Lines[0]).Should().BeFalse();
        SheetStepRules.IsWithinTolerance(Kit("Dana Go", 1500m).Lines[0]).Should().BeTrue("a line with no tolerance cannot be outside it");
        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [within], "Carla Diaz", true, null))).Should().NotThrow();
        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [outside], "Carla Diaz", true, null))).Should().Throw<BusinessRuleException>()
            .WithMessage("Flour is outside its tolerance: fail the check, for the Storekeeper to weigh it again.");
        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [outside], "Carla Diaz", false, "Flour 21 g over"))).Should().NotThrow();
    }

    private static Pack Kit(string? weighedBy, decimal? actual) => new()
    {
        GroupName = "Dry",
        WeighedBy = weighedBy,
        Lines = [new PackLine { IngredientName = "Flour", Grams = 1000m, ActualGrams = actual, Lot = actual is null ? null : "L-1" }],
        Status = PackStatus.OnHand,
    };
}

