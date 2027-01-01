using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;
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
    public void The_shortfall_is_what_neither_pre_weigh_nor_the_warehouse_has()
    {
        var line = new MaterialRequirementLine { MaterialName = "Flour", RequiredGrams = 1000m, PreWeighCounted = 300m };

        MaterialRequirementRules.ShortfallOf(line).Should().BeNull("the warehouse is not read yet");
        line.WarehouseGrams = 500m;
        MaterialRequirementRules.ShortfallOf(line).Should().Be(200m);
        line.WarehouseGrams = 900m;
        MaterialRequirementRules.ShortfallOf(line).Should().Be(0m);
        MaterialRequirementRules.Differs(900m, 1000m).Should().BeTrue();
        MaterialRequirementRules.Differs(900m, 900m).Should().BeFalse();
        MaterialRequirementRules.Differs(null, 900m).Should().BeFalse("not counted yet");
    }

    [Test]
    public void The_warehouses_stock_is_what_it_can_still_give_and_unknown_for_a_material_it_hasnt_got_in_grams()
    {
        var requirement = new MaterialRequirement
        {
            Lines = [new() { RmsMaterialId = 1, MaterialName = "Flour" }, new() { RmsMaterialId = 2, MaterialName = "Eggs", WarehouseGrams = 5m }, new() { RmsMaterialId = 3, MaterialName = "Salt" }],
        };
        var at = new DateTime(2026, 12, 1, 8, 0, 0);

        MaterialRequirementRules.TakeWarehouse(requirement, [new MmsStock(1, "Flour", "G", 50000m, 20000m), new MmsStock(2, "Eggs", "pc", 300m, 0m)], at);

        requirement.Lines.Select(l => l.WarehouseGrams).Should().Equal([30000m, null, null], "20 kg of the flour is promised already, the eggs are kept by the piece, and MMS has no salt");
        requirement.WarehouseReadAt.Should().Be(at);
    }

    [Test]
    public void Every_line_is_counted_0_when_theres_none_and_a_schedule_needs_its_day()
    {
        var requirement = new MaterialRequirement { Lines = [new() { Id = 1, MaterialName = "Flour" }, new() { Id = 2, MaterialName = "Water" }] };

        MaterialRequirementRules.EnsureCounted(requirement, new Dictionary<int, decimal?> { [1] = 0m, [2] = 5m });
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCounted(requirement, new Dictionary<int, decimal?> { [1] = 0m, [2] = null }))
            .Should().Throw<BusinessRuleException>().WithMessage("Count Water too*");
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCounted(requirement, new Dictionary<int, decimal?> { [1] = -1m, [2] = 0m }))
            .Should().Throw<BusinessRuleException>().WithMessage("Flour's count cannot be below 0.");
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCanWorkOut(new SavedPlan { Name = "Monday" }))
            .Should().Throw<BusinessRuleException>().WithMessage("Monday is not a Production Schedule*");
        FluentActions.Invoking(() => MaterialRequirementRules.EnsureCanWorkOut(new SavedPlan { Name = "Monday", ScheduleNumber = "PS-2026-0001" }))
            .Should().Throw<BusinessRuleException>().WithMessage("PS-2026-0001 has no production day*");
    }
}
