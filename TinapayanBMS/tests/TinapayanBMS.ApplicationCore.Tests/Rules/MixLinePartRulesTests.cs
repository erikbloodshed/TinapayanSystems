using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class MixLinePartRulesTests
{
    private const int Main = 1;
    private const int Dry = 2;
    private const int Wet = 3;

    private static IReadOnlyList<LinePart> Move(IReadOnlyList<LinePart> parts, int from, int to, decimal? grams) =>
        MixLinePartRules.Move(parts, "Sugar", 1200m, Main, from, to, grams);

    [Test]
    public void Moving_a_whole_line_moves_its_rest_there()
    {
        Move([], Main, Dry, null).Should().Equal(new LinePart(Dry, null));
    }

    [Test]
    public void Moving_some_grams_off_the_rest_makes_a_part_of_them_and_keeps_the_rest_where_it_is()
    {
        Move([], Main, Wet, 300m).Should().Equal(new LinePart(Main, null), new LinePart(Wet, 300m));
    }

    [Test]
    public void Moving_more_grams_to_a_part_adds_to_it()
    {
        Move([new(Main, null), new(Wet, 300m)], Main, Wet, 100m).Should().Equal(new LinePart(Main, null), new LinePart(Wet, 400m));
    }

    [Test]
    public void Moving_some_of_a_part_to_another_group_takes_it_off_the_part()
    {
        Move([new(Main, null), new(Wet, 300m)], Wet, Dry, 100m).Should().Equal(new LinePart(Main, null), new LinePart(Dry, 100m), new LinePart(Wet, 200m));
    }

    [Test]
    public void Moving_a_part_into_the_rests_group_gives_it_back_to_the_rest_and_a_line_whole_in_the_first_group_is_saved_as_nothing()
    {
        Move([new(Main, null), new(Wet, 300m)], Wet, Main, null).Should().BeEmpty();
        Move([new(Dry, null), new(Wet, 300m)], Wet, Dry, 300m).Should().Equal(new LinePart(Dry, null));
    }

    [Test]
    public void Moving_all_of_the_rest_into_a_group_with_a_part_merges_them_there()
    {
        Move([new(Main, null), new(Wet, 300m)], Main, Wet, null).Should().Equal(new LinePart(Wet, null));
        Move([new(Main, null), new(Wet, 300m)], Main, Wet, 900m).Should().Equal(new LinePart(Wet, null));
    }

    [Test]
    public void Moving_the_rest_of_a_split_line_keeps_its_parts()
    {
        Move([new(Main, null), new(Wet, 300m)], Main, Dry, null).Should().Equal(new LinePart(Dry, null), new LinePart(Wet, 300m));
    }

    [Test]
    public void A_split_line_saves_its_rest_in_the_first_group_too()
    {
        Move([new(Dry, null), new(Wet, 300m)], Dry, Main, null).Should().Equal(new LinePart(Main, null), new LinePart(Wet, 300m));
    }

    [Test]
    public void Moving_to_the_group_it_came_from_changes_nothing()
    {
        IReadOnlyList<LinePart> parts = [new(Main, null), new(Wet, 300m)];

        Move(parts, Wet, Wet, 100m).Should().BeSameAs(parts);
    }

    [Test]
    [Arguments(0, "Move more than 0 g.")]
    [Arguments(-5, "Move more than 0 g.")]
    [Arguments(901, "That group has only 900 g of Sugar to move.")]
    public void Moving_no_grams_or_more_than_the_group_holds_is_refused(int grams, string message)
    {
        var refused = () => Move([new(Main, null), new(Wet, 300m)], Main, Dry, grams);

        refused.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    [Test]
    public void Moving_from_a_group_with_none_of_the_line_is_refused()
    {
        var refused = () => Move([], Dry, Wet, null);

        refused.Should().Throw<BusinessRuleException>().WithMessage("There is no Sugar in that group to move.");
    }
}
