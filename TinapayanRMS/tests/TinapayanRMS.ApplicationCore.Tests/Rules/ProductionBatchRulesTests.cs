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
