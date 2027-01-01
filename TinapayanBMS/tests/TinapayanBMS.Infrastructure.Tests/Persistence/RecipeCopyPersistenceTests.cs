using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>The copy of RMS's recipes as a sync leaves it (RmsSync over RecipeCopyRepository), read back as the screens read it.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RecipeCopyPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 1, Water = 2, Custard = 50;
    private const int PandesalDough = 10, TartFilling = 20;
    private const int Pandesal = 100, EggTart = 101;

    private RecipeCopyRepository CreateRepository() => new(CreateDbContextFactory());

    /// <summary>Flour, water and a made custard; Pandesal Dough and an Egg Tart's own filling; a product of each.</summary>
    private static FakeRmsRecipeSource Business()
    {
        var rms = new FakeRmsRecipeSource();
        rms.Categories.AddRange([new(1, "Flour", "Ingredient"), new(9, "In-House", "Made")]);
        rms.Ingredients.AddRange(
        [
            new(Flour, "Bread Flour", 1, "Flour", "Purchased"),
            new(Water, "Water", 1, "Flour", "Purchased"),
            new(Custard, "Custard", 9, "In-House", "Made", 5m, null, null, 77),
        ]);
        rms.Boms.AddRange([new(Custard, Water, 300m, false), new(Custard, Flour, 100m, false)]);
        rms.Mixes[PandesalDough] = new(new(PandesalDough, "Pandesal Dough", 1, "Dough", 1, 1600m, null), [new(Flour, "Bread Flour", 1000m, true), new(Water, "Water", 600m, false)]);
        rms.Mixes[TartFilling] = new(new(TartFilling, "Egg Tart Filling", 2, "Filling", 2, 1000m, "Egg Tart"), [new(Custard, "Custard", 1000m, false)]);
        rms.AddProduct(Pandesal, "Pandesal", PandesalDough, 40m);
        rms.AddProduct(EggTart, "Egg Tart", TartFilling, 50m, addIns: [new(Water, "Water", 10m)]);
        return rms;
    }

    [Test]
    public async Task The_copy_reads_back_as_RMS_gave_it()
    {
        await SyncAsync(Business());
        var repository = CreateRepository();

        (await repository.GetCategoriesAsync(Cancellation)).Select(c => c.Name).Should().Equal("Flour", "In-House");
        (await repository.GetIngredientsAsync(Cancellation)).Should().ContainEquivalentOf(new RmsIngredient(Custard, "Custard", 9, "In-House", "Made", 5m, null, null, 77));
        (await repository.GetMixesAsync(Cancellation)).Select(m => m.Name).Should().Equal("Pandesal Dough", "Egg Tart Filling");
        var dough = await repository.GetMixAsync(PandesalDough, Cancellation);
        dough.Lines.Should().Equal(new RmsMixLine(Flour, "Bread Flour", 1000m, true), new RmsMixLine(Water, "Water", 600m, false));
        (await repository.GetProductsAsync(Cancellation)).Select(p => p.Name).Should().Equal("Egg Tart", "Pandesal");
    }

    [Test]
    public async Task A_mixs_add_ins_are_what_its_products_and_made_ingredients_put_on_top_of_it()
    {
        var rms = Business();
        rms.Boms.Add(new(Custard, Flour, 20m, true));
        rms.AddProduct(102, "Big Egg Tart", TartFilling, 90m, addIns: [new(Water, "Water", 15m), new(Flour, "Bread Flour", 5m)]);
        await SyncAsync(rms);
        var repository = CreateRepository();

        (await repository.GetMixAddInsAsync(TartFilling, Cancellation)).Should().BeEquivalentTo(
            [
                new MixAddIn(Water, "Water", [new("Big Egg Tart", 15m), new("Egg Tart", 10m)]),
                new MixAddIn(Flour, "Bread Flour", [new("Big Egg Tart", 5m)]),
            ],
            o => o.WithStrictOrdering());
        (await repository.GetMixAddInsAsync(77, Cancellation)).Should().BeEquivalentTo([new MixAddIn(Flour, "Bread Flour", [new("Custard", 20m)])]);
        (await repository.GetMixAddInsAsync(PandesalDough, Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task An_ingredients_allergens_and_tolerance_and_a_products_recipe_version_are_copied()
    {
        var rms = Business();
        rms.Ingredients[0] = rms.Ingredients[0] with { Allergens = ["Wheat", "Soy"], TolerancePercent = 2m };
        var savedAt = new DateTime(2026, 11, 28, 9, 30, 0);
        var pandesal = rms.Recipes.FindIndex(r => r.ProductId == Pandesal);
        rms.Recipes[pandesal] = rms.Recipes[pandesal] with { RecipeVersion = 3, RecipeVersionSavedAt = savedAt };
        await SyncAsync(rms);

        var data = await CreateRepository().GetPlanningDataAsync(Cancellation);

        data.Allergens[Flour].Should().Equal("Wheat", "Soy");
        data.Tolerances.Should().Equal(new Dictionary<int, decimal> { [Flour] = 2m });
        data.Products[Pandesal].Should().Match<PlanProduct>(p => p.RecipeVersion == 3 && p.RecipeVersionSavedAt == savedAt);
        data.Products[EggTart].RecipeVersion.Should().BeNull();
    }

    [Test]
    public async Task The_planning_data_has_the_recipes_add_ins_and_boms_in_order()
    {
        await SyncAsync(Business());

        var data = await CreateRepository().GetPlanningDataAsync(Cancellation);

        var tart = data.Recipes[EggTart].Sections.Should().ContainSingle().Subject;
        tart.Should().Match<PlanSection>(s => s.SubAssemblyId == TartFilling && s.AuthoredField == UsageAuthoredField.WeightPerPiece && s.AuthoredValue == 50m);
        tart.Lines.Should().Equal((Custard, 1000m));
        tart.AddIns.Should().Equal((Water, 10m));
        data.Products[EggTart].Sections.Single().LinkedName.Should().BeNull("it is the tart's own filling");
        data.Products[Pandesal].Sections.Single().LinkedName.Should().Be("Pandesal Dough");
        data.Boms[Custard].Should().Equal((Water, 300m), (Flour, 100m));
        data.Ingredients[Custard].Should().Be(new PlanIngredient(Custard, IngredientSource.Made, 5m, null, null));
        data.MadeFrom[Custard].Should().Be(77);
    }

    [Test]
    public async Task A_second_sync_drops_what_RMS_no_longer_has_and_leaves_the_mixes_division_and_packs_alone()
    {
        var rms = Business();
        await SyncAsync(rms);
        var main = await AddGroupAsync("Main", 1);
        await new MixLinePartRepository(CreateDbContextFactory()).SetAsync(PandesalDough, Water, [new(main.Id, null)], "Pandesal Dough: Water", Cancellation);
        await new PackRepository(CreateDbContextFactory()).RecordAsync(
            new PrepSession
            {
                PreparedAt = new DateTime(2026, 10, 31, 5, 0, 0),
                Source = PrepSource.Mixes,
                SourceDescription = "Egg Tart Filling × 1",
                Packs = [.. PackRules.PacksFor(
                    new WorksheetMix(TartFilling, "Egg Tart Filling", "Filling", 1m, [new(Custard, "Custard", 1000m)]),
                    [new(main, [new(Custard, "Custard", 1000m)])],
                    new DateTime(2026, 10, 31, 5, 0, 0))],
            },
            Cancellation);

        rms.Mixes.Remove(TartFilling);
        rms.Products.RemoveAll(p => p.Id == EggTart);
        rms.Recipes.RemoveAll(r => r.ProductId == EggTart);
        await SyncAsync(rms);

        var repository = CreateRepository();
        (await repository.GetMixesAsync(Cancellation)).Select(m => m.Id).Should().Equal(PandesalDough);
        (await repository.GetProductsAsync(Cancellation)).Select(p => p.Id).Should().Equal(Pandesal);
        var gone = () => repository.GetMixAsync(TartFilling, Cancellation);
        await gone.Should().ThrowAsync<BusinessRuleException>().WithMessage(RecipeCopyRepository.MixGoneText);
        await using var dbContext = CreateDbContext();
        (await dbContext.MixLineParts.CountAsync(Cancellation)).Should().Be(1);
        (await dbContext.Packs.Select(p => p.MixName).ToListAsync(Cancellation)).Should().Equal("Egg Tart Filling");
    }

    [Test]
    public async Task The_last_sync_says_when_and_how_much_and_is_one_row()
    {
        var repository = CreateRepository();
        (await repository.GetLastSyncAsync(Cancellation)).Should().BeNull();

        await SyncAsync(Business(), new DateTime(2026, 10, 31, 6, 0, 0));
        await SyncAsync(Business(), new DateTime(2026, 10, 31, 7, 30, 0));

        var last = await repository.GetLastSyncAsync(Cancellation);
        last.Should().Match<RecipeSync>(s => s.SyncedAt == new DateTime(2026, 10, 31, 7, 30, 0) && s.MixCount == 2 && s.IngredientCount == 3 && s.ProductCount == 2);
        await using var dbContext = CreateDbContext();
        (await dbContext.RecipeSyncs.CountAsync(Cancellation)).Should().Be(1);
    }
}
