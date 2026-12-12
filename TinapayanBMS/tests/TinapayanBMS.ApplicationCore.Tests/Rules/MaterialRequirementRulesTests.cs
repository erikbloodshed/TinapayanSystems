using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class MaterialRequirementRulesTests
{
    [Test]
    public void A_requirement_takes_the_schedules_raw_ingredients_by_name_and_leaves_packaging_out()
    {
        var sheet = PlanSheet.Empty with
        {
            Requisition =
            [
                new RequisitionRow(2, "Water", "Ingredient", 400m, "g", null, null, null, null),
                new RequisitionRow(9, "Box", "Packaging", 40m, "pc", null, null, null, null),
                new RequisitionRow(1, "Flour", "Ingredient", 600m, "g", 1m, "sack", 30m, 1250m),
                new RequisitionRow(3, "Salt", "Ingredient", 0m, "g", null, null, null, null),
            ],
        };

        MaterialRequirementRules.Drafts(sheet).Should().Equal(new RequirementDraft(1, "Flour", 600m), new RequirementDraft(2, "Water", 400m));
    }

    [Test]
    public void The_shortfall_is_what_neither_store_has_once_both_are_counted()
    {
        var line = new MaterialRequirementLine { MaterialName = "Flour", RequiredGrams = 1000m, PreWeighCounted = 300m };

        MaterialRequirementRules.ShortfallOf(line).Should().BeNull("primary storage isn't counted yet");
        line.PrimaryCounted = 500m;
        MaterialRequirementRules.ShortfallOf(line).Should().Be(200m);
        line.PrimaryCounted = 900m;
        MaterialRequirementRules.ShortfallOf(line).Should().Be(0m);
        MaterialRequirementRules.Differs(900m, 1000m).Should().BeTrue();
        MaterialRequirementRules.Differs(900m, 900m).Should().BeFalse();
        MaterialRequirementRules.Differs(null, 900m).Should().BeFalse("not counted yet");
    }

    [Test]
    public void Every_line_is_counted_0_when_theres_none_and_a_schedule_needs_its_day()
    {
        var requirement = new MaterialRequirement { Lines = [new() { Id = 1, MaterialName = "Flour" }, new() { Id = 2, MaterialName = "Water" }] };

        MaterialRequirementRules.EnsureCounted(requirement, new Dictionary<int, decimal?> { [1] = 0m, [2] = 5m });
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCounted(requirement, new Dictionary<int, decimal?> { [1] = 0m, [2] = null }))
            .Should().Throw<BusinessRuleException>().WithMessage("Count Water too*");
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCounted(requirement, new Dictionary<int, decimal?> { [1] = -1m, [2] = 0m }))
            .Should().Throw<BusinessRuleException>().WithMessage("Flour's count can't be below 0.");
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCanWorkOut(new SavedPlan { Name = "Monday" }))
            .Should().Throw<BusinessRuleException>().WithMessage("Monday isn't a Production Schedule*");
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCanWorkOut(new SavedPlan { Name = "Monday", ScheduleNumber = "PS-2026-0001" }))
            .Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 has no production day*");
    }
}
