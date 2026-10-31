using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Tests.Rules;

public class WorksheetRulesTests
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);

    private static readonly ComponentGroup Main = new() { Id = 1, Name = "Main", SortOrder = 1 };
    private static readonly ComponentGroup Wet = new() { Id = 3, Name = "Wet", SortOrder = 3, UseByHours = 12 };
    private static readonly ComponentGroup[] Groups = [Main, Wet];

    // Flour (category 10) goes in Main by its category, milk (category 20) in Wet; yeast has no category group.
    private static readonly Dictionary<int, int> CategoryOf = new() { [1] = 10, [2] = 30, [3] = 20 };

    private static readonly GroupResolver Resolver = new(
    [
        new GroupAssignment { Scope = AssignmentScope.Category, RmsCategoryId = 10, GroupId = Main.Id },
        new GroupAssignment { Scope = AssignmentScope.Category, RmsCategoryId = 20, GroupId = Wet.Id },
    ]);

    private static readonly RmsMixDetail Pandesal = new(
        new RmsMix(7, "Pandesal Dough", 1, "Dough", 1, 1465m, null),
        [new(1, "Flour", 1000m, true), new(2, "Yeast", 15m, false), new(3, "Milk", 450m, false)]);

    [Fact]
    public void A_mix_picked_by_hand_brings_its_lines_with_their_categories()
    {
        var mix = WorksheetRules.FromMix(Pandesal, 2.5m, CategoryOf);

        mix.Should().Match<WorksheetMix>(m => m.SubAssemblyId == 7 && m.Name == "Pandesal Dough" && m.Role == "Dough" && m.Batches == 2.5m);
        mix.LinesPerBatch.Should().Equal(new WeighLine(1, "Flour", 10, 1000m), new WeighLine(2, "Yeast", 30, 15m), new WeighLine(3, "Milk", 20, 450m));
    }

    [Fact]
    public void A_mix_picked_by_hand_is_refused_batches_that_arent_whole_or_a_half()
    {
        var refused = () => WorksheetRules.FromMix(Pandesal, 1.25m, CategoryOf);

        refused.Should().Throw<BusinessRuleException>().WithMessage("Pandesal Dough: weigh whole batches*");
    }

    [Fact]
    public void A_plan_brings_its_mixes_in_their_batches_then_its_made_ingredients_once()
    {
        var plan = new PlanSheet(
            [new SheetMix(7, "Pandesal Dough", "Dough", "Pandesal 300 pcs", 2m, 1465m, string.Empty, [new(1, "Flour", 1000m)])],
            [new SheetPrepared(50, 9, "Custard", 600m, [new(3, "Milk", 500m), new(4, "Sugar", 100m)])],
            [],
            [],
            [],
            0m,
            0m);

        var mixes = WorksheetRules.FromPlan(plan, CategoryOf);

        mixes.Select(m => (m.SubAssemblyId, m.Name, m.Role, m.Batches)).Should().Equal(
            (7, "Pandesal Dough", "Dough", 2m), (9, "Custard", PackRules.MadeIngredientRole, 1m));
        mixes[1].LinesPerBatch.Should().Equal(new WeighLine(3, "Milk", 20, 500m), new WeighLine(4, "Sugar", null, 100m));
    }

    [Fact]
    public void The_session_has_every_mixs_packs_batch_by_batch_and_group_by_group()
    {
        var mixes = new[]
        {
            new WorksheetMix(7, "Pandesal Dough", "Dough", 1.5m, [new(1, "Flour", 10, 1000m), new(3, "Milk", 20, 450m)]),
            new WorksheetMix(9, "Custard", PackRules.MadeIngredientRole, 1m, [new(3, "Milk", 20, 500m)]),
        };

        var session = WorksheetRules.SessionFor(mixes, Resolver, Groups, Weighed, PrepSource.Plan, "  Saturday  ", new DateOnly(2026, 11, 7));

        session.Should().Match<PrepSession>(s => s.PreparedAt == Weighed && s.Source == PrepSource.Plan && s.SourceDescription == "Saturday"
            && s.ForDate == new DateOnly(2026, 11, 7));
        session.Packs.Select(p => (p.MixName, p.BatchNumber, p.GroupName, p.TotalGrams)).Should().Equal(
            ("Pandesal Dough", 1, "Main", 1000m),
            ("Pandesal Dough", 1, "Wet", 450m),
            ("Pandesal Dough", 2, "Main", 500m),
            ("Pandesal Dough", 2, "Wet", 225m),
            ("Custard", 1, "Wet", 500m));
    }

    [Fact]
    public void A_worksheet_with_lines_in_no_group_is_refused_naming_every_one_of_every_mix()
    {
        var mixes = new[]
        {
            new WorksheetMix(7, "Pandesal Dough", "Dough", 1m, [new(1, "Flour", 10, 1000m), new(2, "Yeast", 30, 15m)]),
            new WorksheetMix(8, "Ube Filling", "Filling", 1m, [new(4, "Sugar", null, 300m), new(5, "Ube", null, 500m)]),
        };

        var refused = () => WorksheetRules.SessionFor(mixes, Resolver, Groups, Weighed, PrepSource.Mixes, "Picked", null);

        refused.Should().Throw<BusinessRuleException>().WithMessage(
            "Some ingredients have no group, so their packs can't be made: Pandesal Dough (Yeast); Ube Filling (Sugar, Ube). *");
    }

    [Fact]
    public void An_empty_worksheet_is_refused()
    {
        var refused = () => WorksheetRules.SessionFor([], Resolver, Groups, Weighed, PrepSource.Mixes, "Picked", null);

        refused.Should().Throw<BusinessRuleException>().WithMessage("There's nothing to record*");
    }
}
