using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Batches;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.Batches;

/// <summary>What Batches reads: the products' and made ingredients' batches from what's saved, each line in its kit.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class BatchQueriesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Products_linking_a_sub_recipe_share_its_batch_and_an_add_in_makes_another()
    {
        var kits = new KitRepository(CreateDbContextFactory());
        Kit dry = new() { Name = "Dry" }, wet = new() { Name = "Wet" };
        await kits.AddAsync(dry, Cancellation);
        await kits.AddAsync(wet, Cancellation);
        var flourId = await AddIngredientAsync("Flour");
        var waterId = await AddIngredientAsync("Water");
        var ubeId = await AddIngredientAsync("Ube Flavour");
        var doughId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Sweet Dough", RoleId = await AddRoleAsync("Dough") },
            [new RecipeLine(flourId, 600m, KitId: dry.Id), new RecipeLine(waterId, 300m, KitId: wet.Id)],
            Cancellation);
        foreach (var name in new[] { "Plain Pandesal", "Ensaymada" })
        {
            await SaveRecipeAsync(await AddProductAsync(name), new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.Yield, 30m)]));
        }

        await SaveRecipeAsync(await AddProductAsync("Ube Pandesal"), new RecipeDraft(
            [],
            [new LinkedUsageDraft(doughId, UsageAuthoredField.Yield, 30m) { AddIns = [new AddInLine(ubeId, 20m, wet.Id)] }]));
        await AddProductAsync("Nothing Yet");

        var read = await CreateQueries().ReadAsync(Cancellation);

        read.Kits.Select(k => k.Name).Should().Equal("Dry", "Wet");
        read.Batches.Select(b => $"{b.Name}: {string.Join(", ", b.UsedBy)}")
            .Should().Equal("Sweet Dough: Ensaymada, Plain Pandesal", "Sweet Dough + Ube Flavour: Ube Pandesal");
        read.Batches[1].Lines.Select(l => (l.Name, l.Grams, l.KitId))
            .Should().Equal(("Flour", 600m, (int?)dry.Id), ("Water", 300m, wet.Id), ("Ube Flavour", 20m, wet.Id));
    }

    [Test]
    public async Task A_made_ingredient_s_sub_recipe_and_add_ins_are_a_batch_each_add_in_in_its_kit_and_a_composite_s_own_section_is_one_too()
    {
        var sugarId = await AddIngredientAsync("Sugar");
        var butterId = await AddIngredientAsync("Butter");
        var vanillaId = await AddIngredientAsync("Vanilla");
        Kit wet = new() { Name = "Wet" };
        await new KitRepository(CreateDbContextFactory()).AddAsync(wet, Cancellation);
        var icingId = await AddMadeIngredientAsync("Butter Icing", [(sugarId, 400m), (butterId, 200m)]);
        var materials = new RawMaterialRepository(CreateDbContextFactory());
        await materials.SaveAsync((await materials.GetByIdAsync(icingId, Cancellation))!, brandPrices: null, [new AddInLine(vanillaId, 5m, wet.Id)], Cancellation);
        var pandesalId = await AddProductAsync("Pandesal");
        var ensaymadaId = await AddProductAsync("Ensaymada");
        await new ProductRepository(CreateDbContextFactory()).SaveAsync(
            new Product { Name = "Pasalubong Box", IsComposite = true },
            new RecipeDraft(
                [new NewSubRecipeDraft(await AddRoleAsync("Topping", sortOrder: 3, isProductOwned: true), [(sugarId, 100m)], UsageAuthoredField.WeightPerPiece, 10m, SectionName: "Glaze")],
                []) { Components = [(pandesalId, 6), (ensaymadaId, 4)] },
            packagingLink: null,
            packagingLines: null,
            costing: null,
            Cancellation);

        var read = await CreateQueries().ReadAsync(Cancellation);

        read.Batches.Select(b => string.Join(", ", b.UsedBy))
            .Should().Equal("Butter Icing" + BatchQueries.MadeIngredientSuffix, "Pasalubong Box");
        read.Batches[0].Name.Should().Be("Butter Icing Base + Vanilla");
        read.Batches[0].Lines.Select(l => (l.Name, l.KitId)).Should().Equal(("Sugar", (int?)null), ("Butter", null), ("Vanilla", wet.Id));
    }

    [Test]
    public async Task Each_line_knows_the_stored_lines_it_stands_for_and_the_records_they_re_part_of()
    {
        Kit dry = new() { Name = "Dry" };
        await new KitRepository(CreateDbContextFactory()).AddAsync(dry, Cancellation);
        var flourId = await AddIngredientAsync("Flour");
        var ubeId = await AddIngredientAsync("Ube Flavour");
        var vanillaId = await AddIngredientAsync("Vanilla");

        // A sub-recipe on Sub-Recipes, which two products link with the same add-in.
        var doughId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Sweet Dough", RoleId = await AddRoleAsync("Dough") }, [new RecipeLine(flourId, 600m, KitId: dry.Id)], Cancellation);
        var ubePandesalId = await AddProductAsync("Ube Pandesal");
        var ubeRollId = await AddProductAsync("Ube Roll");
        foreach (var productId in new[] { ubePandesalId, ubeRollId })
        {
            await SaveRecipeAsync(productId, new RecipeDraft(
                [],
                [new LinkedUsageDraft(doughId, UsageAuthoredField.Yield, 30m) { AddIns = [new AddInLine(ubeId, 20m, productId == ubeRollId ? dry.Id : null)] }]));
        }

        // A product's own sections, one a line of the other.
        var spanishBreadId = await AddProductAsync("Spanish Bread");
        await SaveRecipeAsync(spanishBreadId, new RecipeDraft(
            [
                new NewSubRecipeDraft(await AddRoleAsync("Bread Dough", sortOrder: 1, isProductOwned: true), [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m)
                {
                    SectionLines = [new SectionLineDraft(RecipeDraft.SectionIdOf(0, 1), 300m, null, 1)],
                },
                new NewSubRecipeDraft(await AddRoleAsync("Sponge", sortOrder: 2, isProductOwned: true, canGoIntoOtherSections: true), [(flourId, 400m)], UsageAuthoredField.WeightPerPiece, 0m),
            ],
            []));

        // A made ingredient with an add-in.
        var icingId = await AddMadeIngredientAsync("Butter Icing", [(flourId, 100m)]);
        var materials = new RawMaterialRepository(CreateDbContextFactory());
        await materials.SaveAsync((await materials.GetByIdAsync(icingId, Cancellation))!, brandPrices: null, [new AddInLine(vanillaId, 5m, dry.Id)], Cancellation);

        var read = await CreateQueries().ReadAsync(Cancellation);

        static string Shown(KitTarget t) =>
            $"{t.Kind} {t.Position} item {t.ItemId} kit {(t.KitIdAsRead is { } kitId ? $"{kitId}" : "own")} of {string.Join(" and ", t.Records.Select(r => $"{r.Kind} {r.Id}"))}";
        Batch BatchFor(string usedBy) => read.Batches.Single(b => b.UsedBy.Contains(usedBy) && b.ExtraCount > 0);

        var ube = BatchFor("Ube Pandesal");
        ube.Lines[0].Targets.Select(Shown).Should().Equal($"SubRecipeLine 0 item {flourId} kit {dry.Id} of SubRecipes {doughId}");
        ube.Lines[0].Targets.Single().OwnerId.Should().Be(doughId);
        ube.Extras.Single().Targets.Select(Shown).Should().BeEquivalentTo(
            [$"ProductAddIn 0 item {ubeId} kit own of Products {ubePandesalId}", $"ProductAddIn 0 item {ubeId} kit {dry.Id} of Products {ubeRollId}"],
            "the add-in stands for each product's, as each put it in");

        var spanishBread = BatchFor("Spanish Bread");
        var ownSectionId = spanishBread.SubRecipe.SubRecipeId;
        spanishBread.Lines[0].Targets.Select(Shown).Should().Equal(
            [$"SubRecipeLine 0 item {flourId} kit own of SubRecipes {ownSectionId} and Products {spanishBreadId}"], "a product's own section is part of it");
        var spongeId = spanishBread.Extras.Single().ItemId;
        spanishBread.Extras.Single().Targets.Select(Shown).Should().Equal($"ProductSectionLine 1 item {spongeId} kit own of Products {spanishBreadId}");

        BatchFor("Butter Icing" + BatchQueries.MadeIngredientSuffix).Extras.Single().Targets.Select(Shown)
            .Should().Equal($"MadeAddIn 0 item {vanillaId} kit {dry.Id} of RawMaterials {icingId}");
    }

    [Test]
    public async Task Lines_read_here_move_to_another_kit_through_to_every_use_and_the_batch_reads_them_there()
    {
        var kits = new KitRepository(CreateDbContextFactory());
        Kit dry = new() { Name = "Dry" }, wet = new() { Name = "Wet" };
        await kits.AddAsync(dry, Cancellation);
        await kits.AddAsync(wet, Cancellation);
        var flourId = await AddIngredientAsync("Flour");
        var ubeId = await AddIngredientAsync("Ube Flavour");
        var vanillaId = await AddIngredientAsync("Vanilla");
        var doughId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Sweet Dough", RoleId = await AddRoleAsync("Dough") }, [new RecipeLine(flourId, 600m)], Cancellation);
        foreach (var (name, kitId) in new[] { ("Ube Pandesal", (int?)wet.Id), ("Ube Roll", dry.Id) })
        {
            await SaveRecipeAsync(await AddProductAsync(name), new RecipeDraft(
                [],
                [new LinkedUsageDraft(doughId, UsageAuthoredField.Yield, 30m) { AddIns = [new AddInLine(ubeId, 20m, kitId)] }]));
        }

        var spanishBreadId = await AddProductAsync("Spanish Bread");
        await SaveRecipeAsync(spanishBreadId, new RecipeDraft(
            [
                new NewSubRecipeDraft(await AddRoleAsync("Bread Dough", sortOrder: 1, isProductOwned: true), [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m)
                {
                    SectionLines = [new SectionLineDraft(RecipeDraft.SectionIdOf(0, 1), 300m, null, 1)],
                },
                new NewSubRecipeDraft(await AddRoleAsync("Sponge", sortOrder: 2, isProductOwned: true, canGoIntoOtherSections: true), [(flourId, 400m)], UsageAuthoredField.WeightPerPiece, 0m),
            ],
            []));
        var icingId = await AddMadeIngredientAsync("Butter Icing", [(flourId, 100m)]);
        var materials = new RawMaterialRepository(CreateDbContextFactory());
        await materials.SaveAsync((await materials.GetByIdAsync(icingId, Cancellation))!, brandPrices: null, [new AddInLine(ubeId, 2m), new AddInLine(vanillaId, 5m)], Cancellation);

        var read = await CreateQueries().ReadAsync(Cancellation);
        Batch BatchFor(string usedBy) => read.Batches.Single(b => b.UsedBy.Contains(usedBy) && b.ExtraCount > 0);
        var ubeDough = BatchFor("Ube Pandesal");
        ubeDough.Conflicts.Should().ContainSingle("the two products put Ube Flavour in different kits");

        await new BatchKitEditor(kits).PutInKitAsync(
            [ubeDough.Lines[0], .. ubeDough.Extras, .. BatchFor("Spanish Bread").Extras, BatchFor("Butter Icing" + BatchQueries.MadeIngredientSuffix).Extras.Last()],
            dry.Id,
            Cancellation);

        read = await CreateQueries().ReadAsync(Cancellation);
        BatchFor("Ube Pandesal").Lines.Select(l => (l.Name, l.KitId)).Should().Equal(("Flour", (int?)dry.Id), ("Ube Flavour", dry.Id));
        BatchFor("Ube Pandesal").Conflicts.Should().BeEmpty("both products' add-ins moved");
        BatchFor("Spanish Bread").Extras.Single().KitId.Should().Be(dry.Id);
        BatchFor("Butter Icing" + BatchQueries.MadeIngredientSuffix).Extras.Select(l => (l.Name, l.KitId))
            .Should().Equal(("Ube Flavour", (int?)null), ("Vanilla", dry.Id));
    }

    private BatchQueries CreateQueries() => new(CreateUnitOfWork(), CreateReader(CreateDbContextFactory()));

    /// <summary>What both of Batches' lists read through, on real repositories.</summary>
    internal static BatchReader CreateReader(Microsoft.EntityFrameworkCore.IDbContextFactory<TinapayanRMS.Infrastructure.TinapayanRMSDbContext> factory) => new(
        new ProductRepository(factory),
        new ProductSubRecipeUsageRepository(factory),
        new SubRecipeRepository(factory),
        new SubRecipeLineRepository(factory),
        new RawMaterialRepository(factory),
        new IngredientBomLineRepository(factory),
        new KitRepository(factory));
}
