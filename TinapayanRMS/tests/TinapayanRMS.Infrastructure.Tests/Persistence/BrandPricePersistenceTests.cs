using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class BrandPricePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>A purchased flour, and the bag and pack units of measure it's bought in (a 25,000 g bag, a 1,000 g pack).</summary>
    private async Task<(int IngredientId, int BagId, int PackId)> SeedPurchasedIngredientAsync()
    {
        var bagId = await GetOrCreateUnitOfMeasureAsync("bag", "bag");
        var packId = await GetOrCreateUnitOfMeasureAsync("pack", "pack");

        await using var dbContext = CreateDbContext();
        var ingredient = new RawMaterial
        {
            Name = "All-Purpose Flour",
            Category = new RawMaterialCategory { Name = "Flour" },
            Source = RawMaterialSource.Purchased,
        };
        dbContext.RawMaterials.Add(ingredient);
        await dbContext.SaveChangesAsync(Cancellation);
        return (ingredient.Id, bagId, packId);
    }

    /// <summary>A satin ribbon measured in cm, and the roll unit of measure it's bought in (a 1,000 cm roll).</summary>
    private async Task<(int PackagingMaterialId, int RollId)> SeedPackagingMaterialAsync()
    {
        var centimeterId = await GetOrCreateUnitOfMeasureAsync("centimeter", "cm");
        var rollId = await GetOrCreateUnitOfMeasureAsync("roll", "roll");

        await using var dbContext = CreateDbContext();
        var packagingMaterial = new RawMaterial
        {
            Type = RawMaterialType.Packaging,
            Name = "Satin Ribbon",
            Category = new RawMaterialCategory { Name = "Ribbons" },
            BaseUnitId = centimeterId,
        };
        dbContext.RawMaterials.Add(packagingMaterial);
        await dbContext.SaveChangesAsync(Cancellation);
        return (packagingMaterial.Id, rollId);
    }

    private async Task<RawMaterial> GetMaterialAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterials.AsNoTracking().SingleAsync(m => m.Id == id, Cancellation);
    }

    private async Task<List<RawMaterialPriceHistory>> GetHistoryAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterialPriceHistories.AsNoTracking().Where(h => h.RawMaterialId == id).OrderBy(h => h.Id).ToListAsync(Cancellation);
    }

    private static RawMaterialBrandPrice Brand(string? brand, int? packId, decimal baseUnitsPerPack, decimal price, int? supplierId = null) =>
        new() { SupplierId = supplierId, Brand = brand, PackUnitId = packId, BaseUnitsPerPack = baseUnitsPerPack, ContentsQuantity = baseUnitsPerPack, Price = price };

    [Test]
    public async Task GetAllAsync_reads_every_materials_prices_with_their_units_material_by_material()
    {
        var (flourId, bagId, packId) = await SeedPurchasedIngredientAsync();
        var (ribbonId, rollId) = await SeedPackagingMaterialAsync();
        var repository = CreateBrandPriceRepository();
        await repository.SetAsync(ribbonId, [Brand(null, rollId, 1000m, 120m)], Cancellation);
        await repository.SetAsync(flourId, [Brand("Gold", bagId, 25000m, 1250m), Brand("Silver", packId, 1000m, 55m)], Cancellation);

        var prices = await repository.GetAllAsync(Cancellation);

        prices.Select(p => (p.RawMaterialId, p.Brand, p.Price)).Should().Equal(
            (flourId, "Gold", 1250m), (flourId, "Silver", 55m), (ribbonId, null, 120m));
        prices[0].BaseUnitsPerPack.Should().Be(25000m);
        prices[0].PackUnit!.Name.Should().Be("bag");
        prices[2].PackUnit!.Name.Should().Be("roll");
    }

    [Test]
    public async Task A_single_brand_prices_the_ingredient_per_gram_through_its_unit()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();

        await SetPackPriceAsync(ingredientId, bagId, 25000m, 900m);

        (await GetMaterialAsync(ingredientId)).CostPerBaseUnit.Should().Be(0.036m); // 900 / 25,000 g
    }

    [Test]
    public async Task A_price_with_no_unit_is_a_price_per_base_unit()
    {
        var (packagingMaterialId, _) = await SeedPackagingMaterialAsync();

        await SetPriceAsync(packagingMaterialId, 0.05m);

        (await GetMaterialAsync(packagingMaterialId)).CostPerBaseUnit.Should().Be(0.05m);
    }

    [Test]
    public async Task A_packaging_material_is_priced_per_base_unit_through_its_unit()
    {
        var (packagingMaterialId, rollId) = await SeedPackagingMaterialAsync();

        await SetPackPriceAsync(packagingMaterialId, rollId, 1000m, 45m);

        (await GetMaterialAsync(packagingMaterialId)).CostPerBaseUnit.Should().Be(0.045m);
    }

    [Test]
    public async Task The_ingredient_is_costed_at_the_dearest_brand_per_gram_whatever_units_they_are_in()
    {
        var (ingredientId, bagId, packId) = await SeedPurchasedIngredientAsync();

        // ₱900 a 25 kg bag is ₱0.036/g; ₱40 a 1 kg pack is ₱0.04/g, dearer despite the lower price.
        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m), Brand("Wellington", packId, 1000m, 40m)], Cancellation);

        (await GetMaterialAsync(ingredientId)).CostPerBaseUnit.Should().Be(0.04m);
        var saved = await CreateBrandPriceRepository().GetForRawMaterialAsync(ingredientId, Cancellation);
        saved.Select(p => (p.Brand, p.PackUnit!.Name, p.Price)).Should().Equal(("Gold Medal", "bag", 900m), ("Wellington", "pack", 40m));
    }

    [Test]
    public async Task A_new_cost_logs_the_dearest_brands_price_dated_today()
    {
        var (ingredientId, bagId, packId) = await SeedPurchasedIngredientAsync();

        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m), Brand("Wellington", packId, 1000m, 40m)], Cancellation);

        var entry = (await GetHistoryAsync(ingredientId)).Should().ContainSingle().Subject;
        (entry.Date, entry.Brand, entry.PackUnitId, entry.BaseUnitsPerPack, entry.Price).Should().Be((Today, "Wellington", (int?)packId, 1000m, 40m));
    }

    [Test]
    public async Task Saving_brands_that_leave_the_cost_as_it_was_logs_nothing()
    {
        var (ingredientId, bagId, packId) = await SeedPurchasedIngredientAsync();
        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Wellington", packId, 1000m, 40m)], Cancellation);

        // A cheaper brand doesn't move the cost.
        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Wellington", packId, 1000m, 40m), Brand("Gold Medal", bagId, 25000m, 900m)], Cancellation);

        (await GetHistoryAsync(ingredientId)).Should().ContainSingle();
    }

    [Test]
    public async Task Removing_the_dearest_brand_lowers_the_cost_and_logs_the_next_dearest()
    {
        var (ingredientId, bagId, packId) = await SeedPurchasedIngredientAsync();
        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m), Brand("Wellington", packId, 1000m, 40m)], Cancellation);

        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m)], Cancellation);

        (await GetMaterialAsync(ingredientId)).CostPerBaseUnit.Should().Be(0.036m);
        (await GetHistoryAsync(ingredientId)).Select(h => (h.Brand, h.Price)).Should().Equal(("Wellington", 40m), ("Gold Medal", 900m));
    }

    [Test]
    public async Task Removing_every_brand_makes_the_material_unpriced_and_logs_nothing()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();
        await SetPackPriceAsync(ingredientId, bagId, 25000m, 900m);

        await CreateBrandPriceRepository().SetAsync(ingredientId, [], Cancellation);

        var material = await GetMaterialAsync(ingredientId);
        (material.CostPerBaseUnit, material.BufferedCostPerBaseUnit).Should().Be((0m, 0m));
        (await GetHistoryAsync(ingredientId)).Should().ContainSingle();
    }

    [Test]
    public async Task A_brand_is_saved_trimmed_and_an_empty_one_as_none()
    {
        var (ingredientId, bagId, packId) = await SeedPurchasedIngredientAsync();

        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("  Gold Medal ", bagId, 25000m, 900m), Brand("   ", packId, 1000m, 30m)], Cancellation);

        var saved = await CreateBrandPriceRepository().GetForRawMaterialAsync(ingredientId, Cancellation);
        saved.Select(p => p.Brand).Should().Equal("Gold Medal", null);
    }

    [Test]
    public async Task The_same_brand_can_be_priced_in_two_units()
    {
        var (ingredientId, bagId, packId) = await SeedPurchasedIngredientAsync();

        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m), Brand("Gold Medal", packId, 1000m, 40m)], Cancellation);

        (await CreateBrandPriceRepository().GetForRawMaterialAsync(ingredientId, Cancellation)).Should().HaveCount(2);
    }

    [Test]
    public async Task SetAsync_rejects_a_brand_priced_twice_in_the_same_unit_whatever_its_case()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();

        var act = () => CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m), Brand("gold medal", bagId, 25000m, 950m)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*priced twice*");
        (await CreateBrandPriceRepository().GetForRawMaterialAsync(ingredientId, Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task SetAsync_rejects_a_non_positive_price()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();

        var act = () => SetPackPriceAsync(ingredientId, bagId, 25000m, 0m);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*positive*");
    }

    [Test]
    public async Task SetAsync_rejects_a_pack_that_holds_nothing()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();

        var act = () => CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, 0m, 900m)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*more than 0*");
    }

    // The columns keep 4 places, so each would be stored as 0 and refused by a check constraint, unexplained.
    public static IEnumerable<(decimal, decimal)> TooSmallToStore() =>
    [
        (0.00004m, 900m),
        (25000m, 0.00004m),
    ];

    [Test]
    [MethodDataSource(nameof(TooSmallToStore))]
    public async Task SetAsync_rejects_a_pack_or_price_too_small_to_store(decimal baseUnitsPerPack, decimal price)
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();

        var act = () => CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", bagId, baseUnitsPerPack, price)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*too small to keep*");
    }

    // A price per base unit holds one, whatever contents came with it, so those are never checked.
    [Test]
    public async Task A_price_per_base_unit_is_kept_whatever_contents_it_was_sent_with()
    {
        var (ingredientId, _, _) = await SeedPurchasedIngredientAsync();

        await CreateBrandPriceRepository().SetAsync(ingredientId, [Brand("Gold Medal", null, 0m, 5m)], Cancellation);

        await using var dbContext = CreateDbContext();
        var stored = await dbContext.RawMaterialBrandPrices.AsNoTracking().SingleAsync(p => p.RawMaterialId == ingredientId, Cancellation);
        (stored.BaseUnitsPerPack, stored.ContentsQuantity).Should().Be((1m, 1m));
    }

    // Packs that differ only past the 4th place are stored as the same pack, so they're the same pack priced twice.
    [Test]
    public async Task SetAsync_rejects_a_brand_priced_twice_in_packs_that_differ_only_past_what_is_kept()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();

        var act = () => CreateBrandPriceRepository().SetAsync(
            ingredientId, [Brand("Gold Medal", bagId, 1000.00001m, 900m), Brand("Gold Medal", bagId, 1000.00002m, 950m)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task Two_suppliers_bags_of_different_sizes_are_each_priced_per_gram_by_their_own_size()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();
        var millA = await SupplierIdAsync("Mill A");
        var millB = await SupplierIdAsync("Mill B");

        // ₱900 a 25 kg bag is ₱0.036/g; ₱800 a 20 kg bag is ₱0.04/g, the dearer.
        await CreateBrandPriceRepository().SetAsync(
            ingredientId, [Brand("Gold Medal", bagId, 25000m, 900m, millA), Brand("Gold Medal", bagId, 20000m, 800m, millB)], Cancellation);

        (await GetMaterialAsync(ingredientId)).CostPerBaseUnit.Should().Be(0.04m);
        var entry = (await GetHistoryAsync(ingredientId)).Should().ContainSingle().Subject;
        (entry.SupplierId, entry.BaseUnitsPerPack).Should().Be(((int?)millB, 20000m));
    }

    [Test]
    public async Task SetAsync_rejects_prices_for_a_made_ingredient()
    {
        var recipeId = await AddEmptyRecipeAsync();
        await using var dbContext = CreateDbContext();
        var syrup = new RawMaterial
        {
            Name = "Simple Syrup",
            Category = new RawMaterialCategory { Name = "Fillings" },
            Source = RawMaterialSource.Made,
            WeightLossPercent = 0m,
            SubAssemblyId = recipeId,
        };
        dbContext.RawMaterials.Add(syrup);
        await dbContext.SaveChangesAsync(Cancellation);

        var act = () => SetPriceAsync(syrup.Id, 0.05m);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*purchased*");
    }

    [Test]
    public async Task SetAsync_rejects_a_nonexistent_material()
    {
        var act = () => SetPriceAsync(999_999, 0.05m);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task The_price_history_lists_newest_first_with_each_entrys_unit()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();
        await SetPriceAsync(ingredientId, 0.05m);
        await SetPackPriceAsync(ingredientId, bagId, 25000m, 900m);

        var history = await new RawMaterialPriceHistoryRepository(CreateDbContextFactory()).GetForRawMaterialAsync(ingredientId, Cancellation);

        history.Select(h => (h.Date, h.Price, h.PackUnit?.Name)).Should().Equal((Today, 900m, "bag"), (Today, 0.05m, null));
    }

    [Test]
    public async Task The_whole_price_history_lists_each_materials_entries_together_newest_first()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();
        var (ribbonId, rollId) = await SeedPackagingMaterialAsync();
        await SetPriceAsync(ingredientId, 0.05m);
        await SetPackPriceAsync(ribbonId, rollId, 1000m, 120m);
        await SetPackPriceAsync(ingredientId, bagId, 25000m, 900m);

        var history = await new RawMaterialPriceHistoryRepository(CreateDbContextFactory()).GetAllAsync(Cancellation);

        history.Select(h => (h.RawMaterialId, h.Price, h.PackUnit?.Name)).Should().Equal(
            (ingredientId, 900m, "bag"), (ingredientId, 0.05m, null), (ribbonId, 120m, "roll"));
    }

    [Test]
    public async Task Deleting_a_price_history_entry_leaves_the_cost_as_it_is()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();
        await SetPackPriceAsync(ingredientId, bagId, 25000m, 900m);
        var entry = (await GetHistoryAsync(ingredientId)).Single();

        await new RawMaterialPriceHistoryRepository(CreateDbContextFactory()).DeleteAsync(entry.Id, Cancellation);

        (await GetHistoryAsync(ingredientId)).Should().BeEmpty();
        (await GetMaterialAsync(ingredientId)).CostPerBaseUnit.Should().Be(0.036m);
    }

    [Test]
    public async Task Deleting_a_nonexistent_price_history_entry_is_rejected()
    {
        var act = () => new RawMaterialPriceHistoryRepository(CreateDbContextFactory()).DeleteAsync(999_999, Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task Deleting_a_material_cascades_to_its_brand_prices_and_price_history()
    {
        var (ingredientId, bagId, _) = await SeedPurchasedIngredientAsync();
        await SetPackPriceAsync(ingredientId, bagId, 25000m, 900m);

        await new RawMaterialRepository(CreateDbContextFactory()).DeleteAsync(ingredientId, Cancellation);

        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterialBrandPrices.AnyAsync(Cancellation)).Should().BeFalse();
        (await dbContext.RawMaterialPriceHistories.AnyAsync(Cancellation)).Should().BeFalse();
    }
}
