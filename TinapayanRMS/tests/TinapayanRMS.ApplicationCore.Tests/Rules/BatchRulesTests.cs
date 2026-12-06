using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

public class BatchRulesTests
{
    private static readonly Kit Main = new() { Id = 1, Name = "Main", SortOrder = 0 };
    private static readonly Kit Dry = new() { Id = 2, Name = "Dry", SortOrder = 1 };
    private static readonly Kit Wet = new() { Id = 3, Name = "Wet", SortOrder = 2 };

    /// <summary>Each kit as "Dry: Flour, Sugar", the batch's own as "Own: ...", in the order KitsOf gives them.</summary>
    private static List<string> KitsOf(params (string Line, int? KitId)[] lines) =>
        [.. BatchRules.KitsOf(lines, l => l.KitId, [Wet, Main, Dry]).Select(g => $"{g.Kit?.Name ?? "Own"}: {string.Join(", ", g.Lines.Select(l => l.Line))}")];

    [Test]
    public void Lines_go_in_their_kits_in_the_kits_order_and_the_rest_in_the_batch_s_own_last() =>
        KitsOf(("Yeast", null), ("Milk", 3), ("Flour", 2), ("Sugar", 2), ("Butter", 1))
            .Should().Equal("Main: Butter", "Dry: Flour, Sugar", "Wet: Milk", "Own: Yeast");

    [Test]
    public void Kits_with_no_lines_are_left_out_and_a_batch_with_none_named_is_all_its_own_kit()
    {
        KitsOf(("Flour", null), ("Sugar", null)).Should().Equal("Own: Flour, Sugar");
        KitsOf().Should().BeEmpty();
    }

    [Test]
    public void A_line_naming_a_kit_that_isn_t_there_goes_in_the_batch_s_own() =>
        KitsOf(("Flour", 2), ("Sugar", 99)).Should().Equal("Dry: Flour", "Own: Sugar");

    private static readonly BatchSource SweetDough = new(10, "Sweet Dough", "Dough", 1, [new("Flour", 600m, 2, 1), new("Water", 300m, 3, 2)]);
    private static readonly BatchSource UbeFilling = new(20, "Ube Filling", "Filling", 2, [new("Ube Halaya", 500m, null, 3)]);
    private static readonly BatchSource Brioche = new(30, "Brioche", "Dough", 1, [new("Flour", 500m, null, 1)]);

    private static BatchLine Ube(decimal grams = 20m, int? kitId = null) => new("Ube Flavour", grams, kitId, 4);

    private static BatchLine Cheese(decimal grams = 15m, int? kitId = null) => new("Cheese", grams, kitId, 5);

    private static IReadOnlyList<Batch> Group(params BatchUse[] uses) => BatchRules.Group([UbeFilling, Brioche, SweetDough], uses, [Wet, Main, Dry]);

    /// <summary>Each batch as "Name: what uses it", in the order Group gives them.</summary>
    private static List<string> Listed(IEnumerable<Batch> batches) => [.. batches.Select(b => $"{b.Name}: {string.Join(", ", b.UsedBy)}")];

    [Test]
    public void Products_putting_in_the_same_on_top_of_a_sub_recipe_share_a_batch_and_others_have_their_own() =>
        Listed(Group(
                new BatchUse("Plain Pandesal", 10, []),
                new BatchUse("Ube Pandesal", 10, [Ube()]),
                new BatchUse("Ensaymada", 10, []),
                new BatchUse("Ube Cheese Pandesal", 10, [Ube(), Cheese()]),
                new BatchUse("Ube Roll", 10, [Ube()]),
                new BatchUse("Ube Roll", 20, [])))
            .Should().Equal(
                "Sweet Dough: Ensaymada, Plain Pandesal",
                "Sweet Dough + Ube Flavour: Ube Pandesal, Ube Roll",
                "Sweet Dough + Ube Flavour + Cheese: Ube Cheese Pandesal",
                "Ube Filling: Ube Roll");

    [Test]
    public void A_sub_recipe_nothing_uses_or_that_isn_t_a_batch_s_is_left_out()
    {
        Listed(Group(new BatchUse("Pandesal", 10, []), new BatchUse("Box", 99, []))).Should().Equal("Sweet Dough: Pandesal");
        Group().Should().BeEmpty();
    }

    [Test]
    public void Extras_put_in_in_another_order_or_with_the_grams_written_otherwise_are_the_same_batch()
    {
        var batches = Group(new BatchUse("Ube Cheese Pandesal", 10, [Ube(20m), Cheese()]), new BatchUse("Cheese Ube Roll", 10, [Cheese(15.0m), Ube(20.00m)]));

        batches.Should().ContainSingle().Which.UsedBy.Should().Equal("Cheese Ube Roll", "Ube Cheese Pandesal");
    }

    [Test]
    public void Batches_with_the_same_extras_at_other_grams_say_the_grams_in_their_names() =>
        Listed(Group(new BatchUse("Ube Pandesal", 10, [Ube(20m)]), new BatchUse("Extra Ube Pandesal", 10, [Ube(35.5m)])))
            .Should().BeEquivalentTo("Sweet Dough + Ube Flavour 20 g: Ube Pandesal", "Sweet Dough + Ube Flavour 35.5 g: Extra Ube Pandesal");

    [Test]
    public void A_batch_s_lines_are_its_sub_recipe_s_then_its_extras_each_in_its_kit()
    {
        var batch = Group(new BatchUse("Ube Pandesal", 10, [Ube(kitId: 3)])).Single();

        batch.Lines.Select(l => (l.Name, l.KitId)).Should().Equal(("Flour", (int?)2), ("Water", 3), ("Ube Flavour", 3));
        batch.Extras.Select(l => l.Name).Should().Equal("Ube Flavour");
        batch.Conflicts.Should().BeEmpty();
        batch.Key.Should().Be(Group(new BatchUse("Ube Roll", 10, [Ube(kitId: 1)])).Single().Key, "the kit isn't part of what tells batches apart");
    }

    [Test]
    public void An_extra_put_in_other_kits_goes_in_the_one_most_picked_and_is_listed()
    {
        var batch = Group(
            new BatchUse("Ube Pandesal", 10, [Ube(kitId: 3)]),
            new BatchUse("Ube Roll", 10, [Ube(kitId: 2)]),
            new BatchUse("Ube Bun", 10, [Ube(kitId: 3)])).Single();

        batch.Extras.Single().KitId.Should().Be(3);
        var conflict = batch.Conflicts.Should().ContainSingle().Subject;
        conflict.Line.Should().Be("Ube Flavour");
        conflict.KitId.Should().Be(3);
        conflict.Picks.Should().Equal(("Ube Pandesal", (int?)3), ("Ube Roll", 2), ("Ube Bun", 3));
    }

    [Test]
    public void A_tie_goes_to_the_kit_that_comes_first_and_the_batch_s_own_comes_last()
    {
        Group(new BatchUse("Ube Pandesal", 10, [Ube(kitId: 3)]), new BatchUse("Ube Roll", 10, [Ube(kitId: 2)]))
            .Single().Extras.Single().KitId.Should().Be(2, "Dry comes before Wet");
        Group(new BatchUse("Ube Pandesal", 10, [Ube()]), new BatchUse("Ube Roll", 10, [Ube(kitId: 3)]))
            .Single().Extras.Single().KitId.Should().Be(3, "the batch's own counts as last");
        Group(new BatchUse("Ube Pandesal", 10, [Ube()]), new BatchUse("Ube Roll", 10, [Ube(kitId: 99)]))
            .Single().Conflicts.Should().BeEmpty("a kit that isn't there is the batch's own");
    }

    /// <summary>A product's add-in as read for <paramref name="productId"/>'s usage of the same id, at <paramref name="position"/>.</summary>
    private static BatchLine AddIn(BatchLine line, int productId, int position = 0) => line with
    {
        Targets = [new KitTarget(KitTargetKind.ProductAddIn, productId, position, line.ItemId, line.KitId, [new RecordRef(RecordKind.Products, productId)])],
    };

    [Test]
    public void A_sub_recipe_s_line_stands_for_its_own_stored_line()
    {
        KitTarget flour = new(KitTargetKind.SubRecipeLine, 40, 0, 1, 2, [new RecordRef(RecordKind.SubRecipes, 40)]);
        BatchSource rye = new(40, "Rye Dough", "Dough", 1, [new BatchLine("Flour", 500m, 2, 1) { Targets = [flour] }]);

        var batch = BatchRules.Group([rye], [new BatchUse("Rye Bread", 40, []), new BatchUse("Rye Roll", 40, [])], [Dry]).Single();

        batch.Lines.Single().Targets.Should().Equal(flour);
    }

    [Test]
    public void An_extra_stands_for_each_use_s_line_however_each_put_its_extras_in()
    {
        var batch = Group(
            new BatchUse("Ube Pandesal", 10, [AddIn(Ube(10m, kitId: 3), 101, 0), AddIn(Cheese(), 101, 1), AddIn(Ube(10m), 101, 2)]),
            new BatchUse("Ube Roll", 10, [AddIn(Cheese(), 102, 0), AddIn(Ube(10m, kitId: 2), 102, 1), AddIn(Ube(10m, kitId: 3), 102, 2)])).Single();

        batch.Extras.Select(e => $"{e.Name}: {string.Join(", ", e.Targets.Select(t => $"{t.OwnerId}@{t.Position}"))}")
            .Should().Equal("Ube Flavour: 101@0, 102@1", "Cheese: 101@1, 102@0", "Ube Flavour: 101@2, 102@2");
        batch.Extras.First().Targets.SelectMany(t => t.Records).Should().Equal(new RecordRef(RecordKind.Products, 101), new RecordRef(RecordKind.Products, 102));
    }

    [Test]
    public void Scaled_multiplies_each_line_and_lays_them_out_by_kit()
    {
        var batch = Group(new BatchUse("Ube Pandesal", 10, [Ube(kitId: null)])).Single();

        BatchRules.Scaled(batch, [Wet, Main, Dry], 2.5m)
            .Select(g => $"{g.Kit?.Name ?? "Own"}: {string.Join(", ", g.Lines.Select(l => $"{l.Line.Name} {l.Total}"))}")
            .Should().Equal("Dry: Flour 1500.0", "Wet: Water 750.0", "Own: Ube Flavour 50.0");
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public void Scaled_refuses_no_batches_or_fewer(int batches)
    {
        var batch = Group(new BatchUse("Pandesal", 10, [])).Single();

        var scale = () => BatchRules.Scaled(batch, [Dry], batches);

        scale.Should().Throw<BusinessRuleException>().WithMessage("Type how many batches, more than 0.");
    }
}
