using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class MixDividerTests
{
    private const int Dough = 10;
    private const int Syrup = 11;
    private const int Flour = 1;
    private const int Sugar = 2;
    private const int Water = 3;

    private static readonly ComponentGroup Main = new() { Id = 1, Name = "Main", SortOrder = 1 };
    private static readonly ComponentGroup Dry = new() { Id = 2, Name = "Dry", SortOrder = 2 };
    private static readonly ComponentGroup Wet = new() { Id = 3, Name = "Wet", SortOrder = 3 };
    private static readonly ComponentGroup[] Groups = [Wet, Main, Dry];

    private static readonly WeighLine FlourLine = new(Flour, "Flour", 1000m);
    private static readonly WeighLine SugarLine = new(Sugar, "Sugar", 1200m);
    private static readonly WeighLine WaterLine = new(Water, "Water", 600m);

    private static MixLinePart Part(int mix, int ingredient, ComponentGroup group, decimal? grams) =>
        new() { RmsSubAssemblyId = mix, RmsIngredientId = ingredient, GroupId = group.Id, Grams = grams };

    private static IEnumerable<(string Group, string Ingredient, decimal Grams)> Flatten(MixDivision division) =>
        division.Groups.SelectMany(g => g.Lines.Select(l => (g.Group.Name, l.Ingredient, l.Grams)));

    [Test]
    public void A_mix_nobody_divided_goes_whole_into_the_first_group()
    {
        var division = new MixDivider([]).Divide(Dough, [FlourLine, SugarLine, WaterLine], 1m, Groups);

        Flatten(division).Should().Equal(("Main", "Flour", 1000m), ("Main", "Sugar", 1200m), ("Main", "Water", 600m));
        division.OverSplit.Should().BeEmpty();
    }

    [Test]
    public void A_split_line_puts_its_parts_grams_in_their_groups_and_the_rest_in_its_rest_group_the_groups_in_their_order()
    {
        var divider = new MixDivider(
        [
            Part(Dough, Sugar, Main, null),
            Part(Dough, Sugar, Wet, 300m),
            Part(Dough, Water, Wet, null),
        ]);

        var division = divider.Divide(Dough, [FlourLine, SugarLine, WaterLine], 1m, Groups);

        Flatten(division).Should().Equal(
            ("Main", "Flour", 1000m), ("Main", "Sugar", 900m), ("Wet", "Sugar", 300m), ("Wet", "Water", 600m));
    }

    [Test]
    public void A_recipe_changed_in_rms_changes_the_rest_only()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Main, null), Part(Dough, Sugar, Dry, 300m)]);

        var division = divider.Divide(Dough, [SugarLine with { Grams = 1300m }], 1m, Groups);

        Flatten(division).Should().Equal(("Main", "Sugar", 1000m), ("Dry", "Sugar", 300m));
    }

    [Test]
    public void Parts_that_take_the_whole_line_leave_its_rest_group_none_of_it()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Main, null), Part(Dough, Sugar, Dry, 400m), Part(Dough, Sugar, Wet, 800m)]);

        var division = divider.Divide(Dough, [SugarLine], 1m, Groups);

        Flatten(division).Should().Equal(("Dry", "Sugar", 400m), ("Wet", "Sugar", 800m));
        division.OverSplit.Should().BeEmpty();
    }

    [Test]
    public void Parts_that_take_more_than_the_recipe_now_has_are_over_split()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Main, null), Part(Dough, Sugar, Dry, 900m), Part(Dough, Sugar, Wet, 500m)]);

        var division = divider.Divide(Dough, [SugarLine], 1m, Groups);

        division.OverSplit.Should().Equal(new OverSplitLine("Sugar", 1200m, 1400m));
        Flatten(division).Should().Equal(("Dry", "Sugar", 900m), ("Wet", "Sugar", 500m));
    }

    [Test]
    public void A_mixs_division_is_its_own_and_no_other_mixs()
    {
        var divider = new MixDivider([Part(Syrup, Sugar, Wet, null)]);

        Flatten(divider.Divide(Syrup, [SugarLine], 1m, Groups)).Should().Equal(("Wet", "Sugar", 1200m));
        Flatten(divider.Divide(Dough, [SugarLine], 1m, Groups)).Should().Equal(("Main", "Sugar", 1200m));
        Flatten(divider.Divide(null, [SugarLine], 1m, Groups)).Should().Equal(("Main", "Sugar", 1200m));
    }

    [Test]
    public void A_made_ingredients_parts_are_scaled_with_its_lines()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Main, null), Part(Dough, Sugar, Dry, 300m)]);

        var division = divider.Divide(Dough, [SugarLine with { Grams = 600m }], 0.5m, Groups);

        Flatten(division).Should().Equal(("Main", "Sugar", 450m), ("Dry", "Sugar", 150m));
    }

    [Test]
    public void A_part_in_a_group_thats_gone_leaves_its_grams_to_the_rest_and_a_rest_there_goes_to_the_first_group()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Wet, null), Part(Dough, Sugar, Dry, 300m)]);

        var division = divider.Divide(Dough, [SugarLine], 1m, [Main, Wet]);
        Flatten(division).Should().Equal(("Wet", "Sugar", 1200m));

        Flatten(divider.Divide(Dough, [SugarLine], 1m, [Main, Dry])).Should().Equal(("Main", "Sugar", 900m), ("Dry", "Sugar", 300m));
    }

    [Test]
    public void An_add_in_in_a_group_of_its_own_goes_whole_there_whatever_its_grams()
    {
        var divider = new MixDivider([Part(Dough, Water, Wet, null)]);

        var division = divider.Divide(Dough, [FlourLine, new WeighLine(Water, "Water", 75m)], 1m, Groups);

        Flatten(division).Should().Equal(("Main", "Flour", 1000m), ("Wet", "Water", 75m));
    }

    [Test]
    public void An_add_in_of_one_of_the_mixs_own_ingredients_goes_whole_into_its_lines_rest_group()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Wet, null), Part(Dough, Sugar, Dry, 300m)]);

        var division = divider.Divide(Dough, [SugarLine, new WeighLine(Sugar, "Sugar", 50m)], 1m, Groups);

        Flatten(division).Should().Equal(("Dry", "Sugar", 300m), ("Wet", "Sugar", 900m), ("Wet", "Sugar", 50m));
        division.OverSplit.Should().BeEmpty("the line's parts with grams are taken from its first line only");
    }

    [Test]
    public void With_no_groups_nothing_is_divided()
    {
        new MixDivider([]).Divide(Dough, [FlourLine], 1m, []).Groups.Should().BeEmpty();
    }

    [Test]
    public void Parts_of_reads_a_lines_parts_as_saved()
    {
        var divider = new MixDivider([Part(Dough, Sugar, Main, null), Part(Dough, Sugar, Dry, 300m)]);

        divider.PartsOf(Dough, Sugar).Should().Equal(new LinePart(Main.Id, null), new LinePart(Dry.Id, 300m));
        divider.PartsOf(Dough, Flour).Should().BeEmpty();
        divider.PartsOf(null, Sugar).Should().BeEmpty();
    }
}
