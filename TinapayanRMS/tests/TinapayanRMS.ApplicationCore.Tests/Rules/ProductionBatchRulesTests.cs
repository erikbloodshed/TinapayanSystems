using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

public class ProductionBatchRulesTests
{
    private static ProductionBatchMember Product(int id) => new() { ProductId = id };

    private static ProductionBatchMember Made(int id) => new() { MadeIngredientId = id };

    public static IEnumerable<decimal> Multipliers() => [1m, 2.5m, 0.0001m];

    public static IEnumerable<decimal> BadMultipliers() => [0m, -1m];

    [Test]
    [MethodDataSource(nameof(Multipliers))]
    public void A_named_batch_shared_by_products_and_made_ingredients_is_valid(decimal multiplier)
    {
        var valid = () => ProductionBatchRules.EnsureValid("Morning Sweet Dough", multiplier, [Product(1), Product(2), Made(1)]);

        valid.Should().NotThrow("a product and a made ingredient can share an id, being of other tables");
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public void A_batch_needs_a_name(string name)
    {
        var act = () => ProductionBatchRules.EnsureValid(name, 1m, [Product(1)]);

        act.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.NameRequiredText);
    }

    [Test]
    public void A_name_longer_than_its_column_is_refused_but_spaces_around_it_dont_count()
    {
        var tooLong = () => ProductionBatchRules.EnsureValid(new string('a', ProductionBatchRules.NameMaxLength + 1), 1m, [Product(1)]);
        var padded = () => ProductionBatchRules.EnsureValid($"  {new string('a', ProductionBatchRules.NameMaxLength)}  ", 1m, [Product(1)]);

        tooLong.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.NameTooLongText);
        padded.Should().NotThrow();
    }

    [Test]
    [MethodDataSource(nameof(BadMultipliers))]
    public void A_multiplier_of_none_or_less_is_refused(decimal multiplier)
    {
        var act = () => ProductionBatchRules.EnsureValid("Morning", multiplier, [Product(1)]);

        act.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.MultiplierText);
    }

    [Test]
    public void No_members_a_member_twice_or_one_of_neither_or_both_kinds_is_refused()
    {
        var none = () => ProductionBatchRules.EnsureValid("Morning", 1m, []);
        var twice = () => ProductionBatchRules.EnsureValid("Morning", 1m, [Product(1), Made(2), Product(1)]);
        var neither = () => ProductionBatchRules.EnsureValid("Morning", 1m, [new ProductionBatchMember()]);
        var both = () => ProductionBatchRules.EnsureValid("Morning", 1m, [new ProductionBatchMember { ProductId = 1, MadeIngredientId = 1 }]);

        none.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.NoMembersText);
        twice.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.RepeatedMemberText);
        neither.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.OneMemberKindText);
        both.Should().Throw<BusinessRuleException>().WithMessage(ProductionBatchRules.OneMemberKindText);
    }

    private static readonly Kit Dry = new() { Id = 2, Name = "Dry", SortOrder = 1 };
    private static readonly Kit Wet = new() { Id = 3, Name = "Wet", SortOrder = 2 };

    private static readonly BatchSource SweetDough = new(10, "Sweet Dough", "Dough", 1, [new("Flour", 1000m, 2, 1), new("Water", 600m, 3, 2), new("Yeast", 100m, null, 3)]);

    private static readonly RecordRef Pandesal = new(RecordKind.Products, 1);
    private static readonly RecordRef UbePandesal = new(RecordKind.Products, 2);
    private static readonly RecordRef Premix = new(RecordKind.RawMaterials, 1);

    private static BatchUse UseBy(RecordRef owner, string name, int subRecipeId, params BatchLine[] extras) => new(name, subRecipeId, extras) { Owner = owner };

    private static readonly BatchUse[] Uses =
    [
        UseBy(Pandesal, "Pandesal", 10),
        UseBy(UbePandesal, "Ube Pandesal", 10, new BatchLine("Ube Flavour", 20m, Wet.Id, 4)),

        // The same product's use of another recipe, and one with no owner (a read that names none), are no member's.
        UseBy(UbePandesal, "Ube Pandesal", 20, new BatchLine("Cheese", 15m, null, 5)),
        new("Spanish Bread", 10, [new BatchLine("Butter", 50m, null, 6)]),
    ];

    [Test]
    public void The_recipe_s_lines_are_laid_out_by_kit_times_the_multiplier_and_the_count()
    {
        var layout = ProductionBatchRules.LayOut(SweetDough, 2.5m, [new(Pandesal, "Pandesal")], Uses, [Wet, Dry], count: 2m);

        layout.Kits.Select(k => $"{k.Kit?.Name ?? "Own"}: {string.Join(", ", k.Lines.Select(l => $"{l.Line.Name} {l.Total}"))}")
            .Should().Equal("Dry: Flour 5000.0", "Wet: Water 3000.0", "Own: Yeast 500.0");
        layout.RecipeWeight.Should().Be(1700m, "one of the recipe, which its members' extras are stated against");
    }

    [Test]
    public void Each_member_shares_the_base_with_its_own_extras_and_one_that_no_longer_uses_the_recipe_is_stale()
    {
        var spanishBread = new RecordRef(RecordKind.Products, 3);

        var layout = ProductionBatchRules.LayOut(
            SweetDough, 1m, [new(UbePandesal, "Ube Pandesal"), new(Premix, "Dry Premix"), new(Pandesal, "Pandesal"), new(spanishBread, "Spanish Bread")], Uses, [Wet, Dry], count: 1m);

        layout.Shares.Select(s => (s.Name, string.Join(", ", s.Extras.Select(e => $"{e.Name} {e.Grams} in {e.KitId}")), s.IsStale)).Should().Equal(
            ("Ube Pandesal", "Ube Flavour 20 in 3", false),
            ("Dry Premix", string.Empty, true),
            ("Pandesal", string.Empty, false),
            ("Spanish Bread", string.Empty, true));
        layout.Stale.Select(s => s.Name).Should().Equal("Dry Premix", "Spanish Bread");
    }

    [Test]
    [MethodDataSource(nameof(BadMultipliers))]
    public void A_count_of_none_or_less_is_refused(decimal count)
    {
        var act = () => ProductionBatchRules.LayOut(SweetDough, 1m, [new(Pandesal, "Pandesal")], Uses, [Wet, Dry], count);

        act.Should().Throw<BusinessRuleException>().WithMessage("Type how many batches, more than 0.");
    }

    [Test]
    public void A_recipe_a_saved_batch_mixes_can_t_be_deleted()
    {
        var one = () => ProductionBatchRules.EnsureNoneMadeOf("Sweet Dough", ["Morning"]);
        var two = () => ProductionBatchRules.EnsureNoneMadeOf("Sweet Dough", ["Afternoon", "Morning"]);
        var none = () => ProductionBatchRules.EnsureNoneMadeOf("Sweet Dough", []);

        one.Should().Throw<BusinessRuleException>().WithMessage("Morning is a saved batch of Sweet Dough, so it can't be deleted. On Batches' Saved tab, delete it first.");
        two.Should().Throw<BusinessRuleException>().WithMessage("Afternoon, Morning are saved batches of Sweet Dough, so it can't be deleted. On Batches' Saved tab, delete them first.");
        none.Should().NotThrow();
    }
}
