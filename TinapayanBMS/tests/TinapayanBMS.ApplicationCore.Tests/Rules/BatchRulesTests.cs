using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

/// <summary>
/// The batches the products make, and one laid out in its kits: TinapayanRMS's BatchRulesTests, as far as they hold here,
/// where a batch is a mix and a product's add-ins (as the plan shares them) and its kits are the component groups.
/// </summary>
public class BatchRulesTests
{
    internal const int Flour = 1, Water = 2, Ube = 3, Cheese = 4, Custard = 5, Sugar = 6;
    internal const int SweetDough = 10, TartFilling = 20;
    internal const int UbeRoll = 100, CheeseRoll = 101, PlainRoll = 102, EggTart = 103, UbeBun = 104, BigUbeRoll = 105, Box = 106, TestRoll = 107;

    internal static readonly ComponentGroup Main = new() { Id = 1, Name = "Main", SortOrder = 1 };
    internal static readonly ComponentGroup Dry = new() { Id = 2, Name = "Dry", SortOrder = 2 };
    internal static readonly ComponentGroup Wet = new() { Id = 3, Name = "Wet", SortOrder = 3 };

    private static readonly RmsPlanLine[] SweetDoughLines = [new(Flour, "Flour", 600m), new(Water, "Water", 400m)];

    internal static readonly RmsMix[] Mixes =
    [
        new(SweetDough, "Sweet Dough", 1, "Dough", 1, 1000m, null),
        new(TartFilling, "Egg Tart Filling", 2, "Filling", 0, 1000m, "Egg Tart"),
    ];

    /// <summary>
    /// Rolls on the Sweet Dough: plain, with ube (two products alike), with 150 g of ube, with cheese; a tart's own filling;
    /// a box of rolls; and a roll whose dough has no lines yet.
    /// </summary>
    internal static PlanningData Business() => PlanningData.From(
        [
            new(UbeRoll, "Ube Roll", "Bread", "Production", false, 1),
            new(UbeBun, "Ube Bun", "Bread", "Production", false, 1),
            new(BigUbeRoll, "Big Ube Roll", "Bread", "Production", false, 1),
            new(CheeseRoll, "Cheese Roll", "Bread", "Production", false, 1),
            new(PlainRoll, "Plain Roll", "Bread", "Production", false, 1),
            new(EggTart, "Egg Tart", "Pastry", "Production", false, 1),
            new(Box, "Roll Box", "Bread", "Production", true, 1),
            new(TestRoll, "Test Roll", "Bread", "Production", false, 1),
        ],
        [
            Roll(UbeRoll, [new(Ube, "Ube Flavour", 100m)]),
            Roll(UbeBun, [new(Ube, "Ube Flavour", 100m)]),
            Roll(BigUbeRoll, [new(Ube, "Ube Flavour", 150m)]),
            Roll(CheeseRoll, [new(Cheese, "Cheese", 80m), new(Sugar, "Sugar", 20m)]),
            Roll(PlainRoll, []),
            new(EggTart, 1, [], [new(TartFilling, "Filling", null, "Filling", "WeightPerPiece", 50m, [new(Custard, "Custard", 1000m)], [])]),
            new(Box, 1, [new(PlainRoll, 6)], []),
            new(TestRoll, 1, [], [new(SweetDough, "Dough", "Sweet Dough", "Dough", "WeightPerPiece", 25m, [], [])]),
        ],
        [
            new(Flour, "Flour", 1, "Flour", "Purchased"),
            new(Water, "Water", 2, "Liquids", "Purchased"),
            new(Ube, "Ube Flavour", 3, "Flavours", "Purchased"),
            new(Cheese, "Cheese", 4, "Dairy", "Purchased"),
            new(Custard, "Custard", 5, "Dairy", "Purchased"),
            new(Sugar, "Sugar", 6, "Sugars", "Purchased"),
        ],
        []);

    private static RmsProductRecipe Roll(int id, RmsPlanLine[] addIns) =>
        new(id, 1, [], [new(SweetDough, "Dough", "Sweet Dough", "Dough", "WeightPerPiece", 25m, SweetDoughLines, addIns)]);

    internal static readonly HashSet<int> Everyone = [UbeRoll, UbeBun, BigUbeRoll, CheeseRoll, PlainRoll, EggTart, Box, TestRoll];

    [Test]
    public void Products_putting_in_the_same_at_the_same_grams_share_a_batch_in_the_roles_order_each_mixs_plain_batch_first()
    {
        var batches = BatchRules.Of(Business(), Mixes, Everyone);

        batches.Select(b => (b.Name, b.Role, string.Join(", ", b.Products))).Should().Equal(
            ("Egg Tart Filling", "Filling", "Egg Tart"),
            ("Sweet Dough", "Dough", "Plain Roll"),
            ("Sweet Dough + Cheese, Sugar", "Dough", "Cheese Roll"),
            ("Sweet Dough + Ube Flavour 100 g", "Dough", "Ube Bun, Ube Roll"),
            ("Sweet Dough + Ube Flavour 150 g", "Dough", "Big Ube Roll"));
        batches[2].Lines.Should().Equal(
            new WeighLine(Flour, "Flour", 600m), new WeighLine(Water, "Water", 400m), new WeighLine(Cheese, "Cheese", 80m), new WeighLine(Sugar, "Sugar", 20m));
        batches[2].BatchWeight.Should().Be(1100m);
    }

    [Test]
    public void Only_the_products_asked_for_make_batches()
    {
        BatchRules.Of(Business(), Mixes, new HashSet<int> { UbeRoll, PlainRoll }).Select(b => b.Name).Should().Equal("Sweet Dough", "Sweet Dough + Ube Flavour");
    }

    [Test]
    public void A_batch_is_laid_out_in_its_kits_as_its_mix_is_divided_add_ins_included_for_the_batches_asked()
    {
        var batch = BatchRules.Of(Business(), Mixes, Everyone).Single(b => b.Name == "Sweet Dough + Cheese, Sugar");
        var divider = new MixDivider(
        [
            new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Water, GroupId = Wet.Id },
            new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Cheese, GroupId = Dry.Id },
        ]);

        var kits = BatchRules.KitsFor(batch, 2.5m, divider, [Wet, Main, Dry]);

        kits.Kits.Select(k => (k.Group.Name, string.Join(", ", k.Lines.Select(l => $"{l.Ingredient} {l.Grams:0.#}")))).Should().Equal(
            ("Main", "Flour 1500, Sugar 50"),
            ("Dry", "Cheese 200"),
            ("Wet", "Water 1000"));
        kits.OverSplitNote.Should().BeNull();
    }

    [Test]
    public void Kits_are_for_whole_batches_or_a_half_on_top()
    {
        var batch = BatchRules.Of(Business(), Mixes, Everyone)[0];

        var none = () => BatchRules.KitsFor(batch, 0m, new MixDivider([]), [Main]);
        var third = () => BatchRules.KitsFor(batch, 1.3m, new MixDivider([]), [Main]);

        none.Should().Throw<BusinessRuleException>().WithMessage("Egg Tart Filling: weigh whole batches*");
        third.Should().Throw<BusinessRuleException>();
    }

    [Test]
    public void A_line_split_into_more_than_the_recipe_has_is_noted()
    {
        var batch = BatchRules.Of(Business(), Mixes, Everyone).Single(b => b.Name == "Sweet Dough");
        var divider = new MixDivider([new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Water, GroupId = Wet.Id, Grams = 500m }]);

        BatchRules.KitsFor(batch, 1m, divider, [Main, Wet]).OverSplitNote.Should().Contain("Sweet Dough (Water: 500 g of 400 g)");
    }
}
