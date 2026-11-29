using AwesomeAssertions;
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

        self.Should().Throw<BusinessRuleException>().WithMessage("dana go weighed one of its kits, so someone else check-weighs it*");
        other.Should().NotThrow();
    }

    [Test]
    public void A_check_needs_every_kit_recorded_and_a_failure_says_what_failed()
    {
        var sheet = new BatchSheet { Number = "BS-2026-0001" };

        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [Kit(null, 1000m)], "Carla Diaz", true, null))).Should().Throw<BusinessRuleException>()
            .WithMessage("Every kit of BS-2026-0001 is recorded before it's check-weighed*");
        ((Action)(() => SheetStepRules.EnsureCanCheck(sheet, [Kit("Dana Go", 1000m)], "Carla Diaz", false, " "))).Should().Throw<BusinessRuleException>()
            .WithMessage("Say what failed, for the kit's Storekeeper to correct.");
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

    private static Pack Kit(string? weighedBy, decimal? actual) => new()
    {
        GroupName = "Dry",
        WeighedBy = weighedBy,
        Lines = [new PackLine { IngredientName = "Flour", Grams = 1000m, ActualGrams = actual, Lot = actual is null ? null : "L-1" }],
        Status = PackStatus.OnHand,
    };
}

