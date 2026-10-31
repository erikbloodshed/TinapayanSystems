using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Tests.Rules;

public class GroupResolverTests
{
    private const int Dough = 10;
    private const int Syrup = 11;
    private const int Flour = 1;
    private const int Sugar = 2;
    private const int Water = 3;
    private const int Salt = 4;
    private const int FlourCategory = 100;
    private const int SweetenerCategory = 101;

    private static readonly ComponentGroup Main = new() { Id = 1, Name = "Main", SortOrder = 1 };
    private static readonly ComponentGroup Dry = new() { Id = 2, Name = "Dry", SortOrder = 2 };
    private static readonly ComponentGroup Wet = new() { Id = 3, Name = "Wet", SortOrder = 3 };

    /// <summary>Flour's category is Main, sugar is Dry wherever it's used, but Wet in the syrup, and water is Wet.</summary>
    private static GroupResolver Resolver() => new(
    [
        new GroupAssignment { Scope = AssignmentScope.Category, RmsCategoryId = FlourCategory, GroupId = Main.Id },
        new GroupAssignment { Scope = AssignmentScope.Ingredient, RmsIngredientId = Sugar, GroupId = Dry.Id },
        new GroupAssignment { Scope = AssignmentScope.Ingredient, RmsIngredientId = Water, GroupId = Wet.Id },
        new GroupAssignment { Scope = AssignmentScope.MixLine, RmsSubAssemblyId = Syrup, RmsIngredientId = Sugar, GroupId = Wet.Id },
    ]);

    [Fact]
    public void A_mix_lines_own_group_wins_over_its_ingredients_which_wins_over_its_categorys()
    {
        var resolver = Resolver();

        resolver.Resolve(Syrup, Sugar, SweetenerCategory).Should().Be(new ResolvedGroup(Wet.Id, AssignmentScope.MixLine));
        resolver.Resolve(Dough, Sugar, SweetenerCategory).Should().Be(new ResolvedGroup(Dry.Id, AssignmentScope.Ingredient));
        resolver.Resolve(Dough, Flour, FlourCategory).Should().Be(new ResolvedGroup(Main.Id, AssignmentScope.Category));
    }

    [Fact]
    public void An_ingredient_nothing_assigns_is_in_no_group()
    {
        Resolver().Resolve(Dough, Salt, categoryId: null).Should().Be(default(ResolvedGroup));
    }

    [Fact]
    public void A_line_with_no_mix_takes_its_ingredients_group_and_never_a_mix_lines()
    {
        Resolver().Resolve(subAssemblyId: null, Sugar, SweetenerCategory).Should().Be(new ResolvedGroup(Dry.Id, AssignmentScope.Ingredient));
    }

    [Fact]
    public void Split_lists_the_groups_in_their_order_with_the_unassigned_lines_last_each_in_the_mixs_order()
    {
        WeighLine flour = new(Flour, "Flour", FlourCategory, 1000m);
        WeighLine water = new(Water, "Water", null, 600m);
        WeighLine salt = new(Salt, "Salt", null, 20m);
        WeighLine sugar = new(Sugar, "Sugar", SweetenerCategory, 100m);

        var split = Resolver().Split(Dough, [water, salt, sugar, flour], [Wet, Dry, Main]);

        split.Select(g => (g.Group?.Name, g.Lines.Select(l => l.Ingredient).ToList())).Should().BeEquivalentTo(
            [("Main", ["Flour"]), ("Dry", ["Sugar"]), ("Wet", ["Water"]), ((string?)null, new List<string> { "Salt" })],
            options => options.WithStrictOrdering());
    }

    [Fact]
    public void Split_leaves_out_a_group_with_no_lines_and_treats_a_deleted_groups_lines_as_unassigned()
    {
        var split = Resolver().Split(Dough, [new WeighLine(Water, "Water", null, 600m), new WeighLine(Flour, "Flour", FlourCategory, 1000m)], [Main]);

        split.Select(g => g.Group?.Name).Should().Equal("Main", null);
    }
}
