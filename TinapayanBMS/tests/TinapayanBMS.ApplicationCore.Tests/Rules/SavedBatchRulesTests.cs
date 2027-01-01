using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using static TinapayanBMS.ApplicationCore.Tests.Rules.BatchRulesTests;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

/// <summary>
/// A batch saved by name: the mixes it can be made of, with their products, and one laid out for some batches in the mix's
/// kits and each product's share. On BatchRulesTests' business.
/// </summary>
public class SavedBatchRulesTests
{
    private static BatchRecipe SweetDoughRecipe() => BatchRules.RecipesOf(Business(), Mixes, Everyone).Single(r => r.SubAssemblyId == SweetDough);

    [Test]
    public void Each_mix_the_products_use_is_a_recipe_with_every_product_using_it_and_what_each_adds()
    {
        var recipes = BatchRules.RecipesOf(Business(), Mixes, Everyone);

        recipes.Select(r => (r.Name, r.Role)).Should().Equal(("Egg Tart Filling", "Filling"), ("Sweet Dough", "Dough"));
        var dough = recipes[1];
        dough.Lines.Should().Equal(new WeighLine(Flour, "Flour", 600m), new WeighLine(Water, "Water", 400m));
        dough.RecipeWeight.Should().Be(1000m);
        dough.Uses.Select(u => (u.Product, u.AddIns.Count)).Should().Equal(
            ("Big Ube Roll", 1), ("Cheese Roll", 2), ("Plain Roll", 0), ("Ube Bun", 1), ("Ube Roll", 1));
        dough.Uses.Single(u => u.ProductId == BigUbeRoll).AddIns.Should().Equal(new WeighLine(Ube, "Ube Flavour", 150m));
    }

    [Test]
    public void A_saved_batch_is_its_mix_times_the_multiplier_and_the_batches_in_its_kits_and_each_products_share_with_kits()
    {
        var divider = new MixDivider(
        [
            new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Water, GroupId = Wet.Id },
            new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Cheese, GroupId = Dry.Id },
        ]);

        var layout = SavedBatchRules.LayOut(
            SweetDoughRecipe(), 2m, 1.5m, [(CheeseRoll, "Cheese Roll"), (PlainRoll, "Plain Roll")], divider, [Main, Dry, Wet]);

        layout.Kits.Kits.Select(k => (k.Group.Name, string.Join(", ", k.Lines.Select(l => $"{l.Ingredient} {l.Grams:0}")))).Should().Equal(
            ("Main", "Flour 1800"), ("Wet", "Water 1200"));
        layout.Kits.OverSplitNote.Should().BeNull();
        layout.RecipeWeight.Should().Be(1000m);
        layout.Shares.Select(s => s.Product).Should().Equal("Cheese Roll", "Plain Roll");
        layout.Shares[0].AddIns.Should().Equal(
            new KitLine(new WeighLine(Cheese, "Cheese", 80m), "Dry"), new KitLine(new WeighLine(Sugar, "Sugar", 20m), "Main"));
        layout.Shares[1].AddIns.Should().BeEmpty();
        layout.Stale.Should().BeEmpty();
    }

    [Test]
    public void A_product_ticked_that_no_longer_uses_the_mix_is_stale_and_named()
    {
        var layout = SavedBatchRules.LayOut(
            SweetDoughRecipe(), 1m, 1m, [(UbeRoll, "Ube Roll"), (EggTart, "Egg Tart"), (999, "Old Roll")], new MixDivider([]), [Main]);

        layout.Shares.Select(s => s.Product).Should().Equal("Ube Roll");
        layout.Stale.Should().Equal("Egg Tart", "Old Roll");
        SavedBatchRules.StaleNote(layout.Stale, "Sweet Dough").Should().Be("Egg Tart and Old Roll no longer use Sweet Dough.");
        SavedBatchRules.StaleNote(["Egg Tart"], "Sweet Dough").Should().Be("Egg Tart no longer uses Sweet Dough.");
        SavedBatchRules.StaleNote([], "Sweet Dough").Should().BeNull();
        var save = () => SavedBatchRules.EnsureNoneStale(layout.Stale, "Sweet Dough");
        save.Should().Throw<BusinessRuleException>().WithMessage("Egg Tart and Old Roll no longer use Sweet Dough. Clear it, then save.");
    }

    [Test]
    public void It_lays_out_only_for_whole_batches_or_a_half_on_top_and_a_multiplier_above_0()
    {
        var recipe = SweetDoughRecipe();

        var third = () => SavedBatchRules.LayOut(recipe, 1m, 1.3m, [], new MixDivider([]), [Main]);
        var none = () => SavedBatchRules.LayOut(recipe, 0m, 1m, [], new MixDivider([]), [Main]);

        third.Should().Throw<BusinessRuleException>();
        none.Should().Throw<BusinessRuleException>();
    }

    [Test]
    public void A_save_needs_a_name_a_mix_a_multiplier_and_each_product_once()
    {
        static SavedBatch Valid() => new()
        {
            Name = "Rolls",
            RmsSubAssemblyId = SweetDough,
            MixName = "Sweet Dough",
            Multiplier = 2m,
            Members = [new SavedBatchMember { RmsProductId = UbeRoll }],
        };

        var valid = () => SavedBatchRules.EnsureValid(Valid());
        valid.Should().NotThrow();
        Refused(b => b.Name = "  ", "Give the batch a name.");
        Refused(b => b.Name = new string('x', SavedBatch.NameMaxLength + 1), "A batch's name can be at most 100 characters.");
        Refused(b => b.RmsSubAssemblyId = 0, "Select the mix the batch is made of.");
        Refused(b => b.Multiplier = 0m, "A batch is more than 0 and at most 100 of its mix.");
        Refused(b => b.Multiplier = 101m, "A batch is more than 0 and at most 100 of its mix.");
        Refused(b => b.Members.Add(new SavedBatchMember { RmsProductId = UbeRoll }), "A product is in the batch only once.");

        static void Refused(Action<SavedBatch> change, string message)
        {
            var batch = Valid();
            change(batch);
            var save = () => SavedBatchRules.EnsureValid(batch);
            save.Should().Throw<BusinessRuleException>().WithMessage(message);
        }
    }

    [Test]
    public void An_add_in_is_weighed_whole_into_its_lines_rest_group_else_the_first_group()
    {
        var divider = new MixDivider(
        [
            new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Water, GroupId = Wet.Id },
            new MixLinePart { RmsSubAssemblyId = SweetDough, RmsIngredientId = Flour, GroupId = Dry.Id, Grams = 100m },
        ]);

        divider.GroupOfWhole(SweetDough, Water, [Main, Dry, Wet]).Should().Be(Wet);
        divider.GroupOfWhole(SweetDough, Flour, [Wet, Dry, Main]).Should().Be(Main);
        divider.GroupOfWhole(SweetDough, Water, [Main, Dry]).Should().Be(Main);
        divider.GroupOfWhole(SweetDough, Water, []).Should().BeNull();
    }
}
