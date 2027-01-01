using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Rms;

/// <summary>A sync from RMS (stood in for) into a real database: all of it or none of it.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RmsSyncTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 1, Box = 50, PandesalDough = 10, SweetDough = 11, Pandesal = 100;

    private static FakeRmsRecipeSource Business()
    {
        var rms = new FakeRmsRecipeSource();
        rms.Ingredients.Add(new(Flour, "Bread Flour", 1, "Flour", "Purchased"));
        rms.Materials.AddRange(
        [
            new(Flour, "Bread Flour", "Ingredient", "g", 0.05m, "sack", 25000m, 1250m),
            new(Box, "Pandesal Bag", "Packaging", "pc", 1.5m, "pack", 100m, 150m),
        ]);
        rms.Mixes[PandesalDough] = new(new(PandesalDough, "Pandesal Dough", 1, "Dough", 1, 1000m, null), [new(Flour, "Bread Flour", 1000m, true)]);
        rms.AddProduct(
            Pandesal,
            "Pandesal",
            PandesalDough,
            40m,
            category: "Bread",
            costing: new(null, 7.5m, 12m, 4.2m),
            packaging: [new(Box, 1m)],
            wastagePercent: 5m);
        return rms;
    }

    [Test]
    public async Task A_sync_copies_the_recipes_materials_prices_and_packaging()
    {
        var synced = await SyncAsync(Business(), new DateTime(2026, 10, 31, 6, 0, 0));

        synced.Should().Match<RecipeSync>(s => s.SyncedAt == new DateTime(2026, 10, 31, 6, 0, 0) && s.MixCount == 1 && s.ProductCount == 1);
        var data = await new RecipeCopyRepository(CreateDbContextFactory()).GetPlanningDataAsync(Cancellation);
        data.Materials[Box].Should().Be(new RmsMaterial(Box, "Pandesal Bag", "Packaging", "pc", 1.5m, "pack", 100m, 150m));
        data.Recipes[Pandesal].PackagingPerUnit.Should().Equal((Box, 1m));
        data.Products[Pandesal].Should().Match<ApplicationCore.Planning.PlanProduct>(p =>
            p.Category == "Bread" && p.WastagePercent == 5m && p.Costing == new RmsProductCosting(null, 7.5m, 12m, 4.2m));
    }

    [Test]
    public async Task RMS_going_away_part_way_leaves_the_last_copy_whole()
    {
        var rms = Business();
        await SyncAsync(rms, new DateTime(2026, 10, 31, 6, 0, 0));

        rms.Mixes[SweetDough] = new(new(SweetDough, "Sweet Dough", 1, "Dough", 1, 900m, null), [new(Flour, "Bread Flour", 900m, false)]);
        rms.RecipesUnavailable = new RmsUnavailableException("Could not reach TinapayanRMS.");
        var sync = () => SyncAsync(rms, new DateTime(2026, 10, 31, 7, 0, 0));

        await sync.Should().ThrowAsync<RmsUnavailableException>();
        var copy = new RecipeCopyRepository(CreateDbContextFactory());
        (await copy.GetMixesAsync(Cancellation)).Select(m => m.Id).Should().Equal(PandesalDough);
        (await copy.GetLastSyncAsync(Cancellation))!.SyncedAt.Should().Be(new DateTime(2026, 10, 31, 6, 0, 0));
    }

    [Test]
    public async Task Saved_plans_are_left_as_they_are()
    {
        await SyncAsync(Business());
        var plans = new SavedPlanRepository(CreateDbContextFactory());
        await plans.SaveAsync(
            new SavedPlan { Name = "Saturday", SavedAt = new DateTime(2026, 10, 30, 17, 0, 0), Lines = [new() { ProductId = Pandesal, ProductName = "Pandesal", Units = 300m }] },
            Cancellation);

        var rms = Business();
        rms.Products.Clear();
        rms.Recipes.Clear();
        await SyncAsync(rms);

        (await plans.GetAllAsync(Cancellation)).Should().ContainSingle().Which.Lines.Single().ProductName.Should().Be("Pandesal");
    }
}
