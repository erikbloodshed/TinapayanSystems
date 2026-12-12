using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class WorksheetRulesTests
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);

    private static readonly ComponentGroup Main = new() { Id = 1, Name = "Main", SortOrder = 1 };
    private static readonly ComponentGroup Wet = new() { Id = 3, Name = "Wet", SortOrder = 3, UseByHours = 12 };
    private static readonly ComponentGroup[] Groups = [Main, Wet];

    // In the dough (mix 7), milk goes in Wet; in the custard (mix 9), 100 g of each batch's milk goes in Wet, the rest in Main.
    private static readonly MixDivider Divider = new(
    [
        new MixLinePart { RmsSubAssemblyId = 7, RmsIngredientId = 3, GroupId = Wet.Id },
        new MixLinePart { RmsSubAssemblyId = 9, RmsIngredientId = 3, GroupId = Main.Id },
        new MixLinePart { RmsSubAssemblyId = 9, RmsIngredientId = 3, GroupId = Wet.Id, Grams = 100m },
    ]);

    private static readonly RmsMixDetail Pandesal = new(
        new RmsMix(7, "Pandesal Dough", 1, "Dough", 1, 1465m, null),
        [new(1, "Flour", 1000m, true), new(2, "Yeast", 15m, false), new(3, "Milk", 450m, false)]);

    [Test]
    public void A_mix_picked_by_hand_brings_its_lines()
    {
        var mix = WorksheetRules.FromMix(Pandesal, 2.5m);

        mix.Should().Match<WorksheetMix>(m => m.SubAssemblyId == 7 && m.Name == "Pandesal Dough" && m.Role == "Dough" && m.Batches == 2.5m && m.PartScale == 1m);
        mix.LinesPerBatch.Should().Equal(new WeighLine(1, "Flour", 1000m), new WeighLine(2, "Yeast", 15m), new WeighLine(3, "Milk", 450m));
    }

    [Test]
    public void A_mix_picked_by_hand_is_refused_batches_that_arent_whole_or_a_half()
    {
        var refused = () => WorksheetRules.FromMix(Pandesal, 1.25m);

        refused.Should().Throw<BusinessRuleException>().WithMessage("Pandesal Dough: weigh whole batches*");
    }

    [Test]
    public void A_plan_brings_its_mixes_in_their_batches_then_its_made_ingredients_once_their_parts_scaled_to_their_mixs_batches()
    {
        var plan = new PlanSheet(
            [new SheetMix(7, "Pandesal Dough", "Dough", "Pandesal 300 pcs", 2m, 1465m, string.Empty, [new(1, "Flour", 1000m)])],
            [
                new SheetPrepared(50, 9, "Custard", 600m, [new(3, "Milk", 500m), new(4, "Sugar", 100m)]),
                new SheetPrepared(51, null, "Syrup", 200m, [new(4, "Sugar", 200m)]),
            ],
            [],
            [],
            [],
            0m,
            0m);

        var mixes = WorksheetRules.FromPlan(plan, new Dictionary<int, decimal> { [7] = 1465m, [9] = 400m });

        mixes.Select(m => (m.SubAssemblyId, m.Name, m.Role, m.Batches, m.PartScale)).Should().Equal(
            (7, "Pandesal Dough", "Dough", 2m, 1m), (9, "Custard", PackRules.MadeIngredientRole, 1m, 1.5m), (null, "Syrup", PackRules.MadeIngredientRole, 1m, 1m));
        mixes[1].LinesPerBatch.Should().Equal(new WeighLine(3, "Milk", 500m), new WeighLine(4, "Sugar", 100m));
    }

    [Test]
    public void The_session_has_every_mixs_packs_batch_by_batch_and_group_by_group()
    {
        var mixes = new[]
        {
            new WorksheetMix(7, "Pandesal Dough", "Dough", 1.5m, [new(1, "Flour", 1000m), new(3, "Milk", 450m)]),
            new WorksheetMix(9, "Custard", PackRules.MadeIngredientRole, 1m, [new(3, "Milk", 500m)], PartScale: 2m),
        };

        var session = WorksheetRules.SessionFor(mixes, Divider, Groups, Weighed, PrepSource.Plan, "  Saturday  ", new DateOnly(2026, 11, 7));

        session.Should().Match<PrepSession>(s => s.PreparedAt == Weighed && s.Source == PrepSource.Plan && s.SourceDescription == "Saturday"
            && s.ForDate == new DateOnly(2026, 11, 7));
        session.Packs.Select(p => (p.MixName, p.BatchNumber, p.GroupName, p.TotalGrams)).Should().Equal(
            ("Pandesal Dough", 1, "Main", 1000m),
            ("Pandesal Dough", 1, "Wet", 450m),
            ("Pandesal Dough", 2, "Main", 500m),
            ("Pandesal Dough", 2, "Wet", 225m),
            ("Custard", 1, "Main", 300m),
            ("Custard", 1, "Wet", 200m));
    }

    [Test]
    public void A_worksheet_with_lines_split_into_more_than_they_have_is_refused_naming_every_one_of_every_mix()
    {
        var mixes = new[]
        {
            new WorksheetMix(9, "Custard", PackRules.MadeIngredientRole, 1m, [new(3, "Milk", 80m)]),
            new WorksheetMix(7, "Pandesal Dough", "Dough", 1m, [new(1, "Flour", 1000m)]),
        };

        var refused = () => WorksheetRules.SessionFor(mixes, Divider, Groups, Weighed, PrepSource.Mixes, "Picked", null);

        refused.Should().Throw<BusinessRuleException>().WithMessage(
            "Some ingredients are split into more than the recipe has: Custard (Milk: 100 g of 80 g). *");
    }

    [Test]
    public void An_empty_worksheet_is_refused()
    {
        var refused = () => WorksheetRules.SessionFor([], Divider, Groups, Weighed, PrepSource.Mixes, "Picked", null);

        refused.Should().Throw<BusinessRuleException>().WithMessage("There's nothing to record*");
    }

    [Test]
    public void A_worksheet_with_no_groups_to_weigh_into_is_refused()
    {
        var refused = () => WorksheetRules.SessionFor(
            [new WorksheetMix(7, "Pandesal Dough", "Dough", 1m, [new(1, "Flour", 1000m)])], Divider, [], Weighed, PrepSource.Mixes, "Picked", null);

        refused.Should().Throw<BusinessRuleException>().WithMessage("There are no groups to weigh into*");
    }
}
