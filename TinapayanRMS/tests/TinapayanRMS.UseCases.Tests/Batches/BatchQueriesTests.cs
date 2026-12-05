using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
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

    private BatchQueries CreateQueries()
    {
        var factory = CreateDbContextFactory();
        return new BatchQueries(
            CreateUnitOfWork(),
            new ProductRepository(factory),
            new ProductSubRecipeUsageRepository(factory),
            new SubRecipeRepository(factory),
            new SubRecipeLineRepository(factory),
            new RawMaterialRepository(factory),
            new IngredientBomLineRepository(factory),
            new KitRepository(factory));
    }
}
