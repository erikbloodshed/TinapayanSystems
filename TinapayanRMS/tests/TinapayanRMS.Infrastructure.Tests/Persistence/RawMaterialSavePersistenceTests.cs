using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// RawMaterialRepository.SaveAsync, the Raw Materials screen's one Save: a material with its alternative
/// units, a new price and its BOM, written in one transaction.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class RawMaterialSavePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private RawMaterialRepository CreateRepository() => new(CreateDbContextFactory());

    private IngredientBomLineRepository CreateBomRepository() => new(CreateDbContextFactory());

    private async Task<int> SeedCategoryAsync()
    {
        await using var dbContext = CreateDbContext();
        var category = new RawMaterialCategory { Name = "Dry goods" };
        dbContext.RawMaterialCategories.Add(category);
        await dbContext.SaveChangesAsync(Cancellation);
        return category.Id;
    }

    private static RawMaterial PurchasedIngredient(string name, int categoryId, int id = 0) =>
        new() { Id = id, Name = name, Type = RawMaterialType.Ingredient, CategoryId = categoryId, Source = RawMaterialSource.Purchased };

    private static RawMaterial MadeIngredient(string name, int categoryId, decimal weightLossPercent, int subAssemblyId, int id = 0) =>
        new()
        {
            Id = id, Name = name, Type = RawMaterialType.Ingredient, CategoryId = categoryId, Source = RawMaterialSource.Made,
            WeightLossPercent = weightLossPercent, SubAssemblyId = subAssemblyId,
        };

    private static RawMaterialUnit Unit(int unitOfMeasureId, decimal baseUnitsPerUnit, int id = 0) =>
        new() { Id = id, UnitOfMeasureId = unitOfMeasureId, BaseUnitsPerUnit = baseUnitsPerUnit };

    [Test]
    public async Task A_new_purchased_ingredient_is_saved_with_its_units_and_a_price_in_a_pack_of_its_own()
    {
        var categoryId = await SeedCategoryAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var packId = await SeedUnitOfMeasureAsync("pack", "pack");
        var flour = PurchasedIngredient("Flour", categoryId);
        var millA = await SupplierIdAsync("Mill A");

        var flourId = await CreateRepository().SaveAsync(flour, [Unit(bagId, 25000m), Unit(packId, 1000m)], [new BrandPriceEntry(millA, "Gold", bagId, 25000m, null, 1250m)], addIns: null, Cancellation);

        flour.Id.Should().Be(0, "the caller's entity is only read, never attached");
        var saved = await CreateRepository().GetByIdAsync(flourId, Cancellation);
        saved!.Units.Select(u => (u.UnitOfMeasureId, u.BaseUnitsPerUnit)).Should().Equal((bagId, 25000m), (packId, 1000m));
        saved.CostPerBaseUnit.Should().Be(0.05m, "₱1,250 a 25,000 g bag");

        await using var dbContext = CreateDbContext();
        var price = await dbContext.RawMaterialPriceHistories.AsNoTracking().SingleAsync(Cancellation);
        (price.SupplierId, price.Brand, price.PackUnitId, price.BaseUnitsPerPack, price.ContentsQuantity, price.ContentsUnitId)
            .Should().Be(((int?)millA, "Gold", bagId, 25000m, 25000m, (int?)null), "the price's bag holds what was typed with it");
        price.UnitId.Should().BeNull("no price is in an alternative unit any more");
        price.Date.Should().Be(Today, "a new cost is logged the day it's saved");
        price.Price.Should().Be(1250m);
    }

    [Test]
    public async Task A_preferred_brand_costs_the_material_and_what_its_made_into_and_dropping_it_goes_back_to_the_dearest()
    {
        var categoryId = await SeedCategoryAsync();
        var repository = CreateRepository();
        var flour = PurchasedIngredient("Flour", categoryId);
        flour.PreferredBrand = " Gold ";
        var flourId = await repository.SaveAsync(flour, [], [BrandPriceEntry.PerBaseUnit("Kingbake", 0.05m), BrandPriceEntry.PerBaseUnit("Gold", 0.04m)], addIns: null, Cancellation);
        var doughId = await AddMadeIngredientAsync("Dough Base", [(flourId, 1000m)]);

        var saved = await repository.GetByIdAsync(flourId, Cancellation);
        saved!.PreferredBrand.Should().Be("Gold", "trimmed as brands are");
        saved.CostPerBaseUnit.Should().Be(0.04m, "Gold's price, not Kingbake's dearer one");
        (await repository.GetByIdAsync(doughId, Cancellation))!.CostPerBaseUnit.Should().Be(0.04m);

        var dearest = PurchasedIngredient("Flour", categoryId, flourId);
        dearest.BufferedCostPerBaseUnit = saved.BufferedCostPerBaseUnit;
        await repository.SaveAsync(dearest, [], [BrandPriceEntry.PerBaseUnit("Kingbake", 0.05m), BrandPriceEntry.PerBaseUnit("Gold", 0.04m)], addIns: null, Cancellation);

        (await repository.GetByIdAsync(flourId, Cancellation))!.CostPerBaseUnit.Should().Be(0.05m, "no brand picked: the dearest");
        (await repository.GetByIdAsync(doughId, Cancellation))!.CostPerBaseUnit.Should().Be(0.05m, "the cascade carries it up");
        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterialPriceHistories.AsNoTracking().OrderBy(h => h.Id).Select(h => h.Brand).ToListAsync(Cancellation))
            .Should().Equal("Gold", "Kingbake");
    }

    [Test]
    public async Task A_new_packaging_material_is_saved_with_its_base_unit_a_unit_and_a_price()
    {
        var categoryId = await SeedCategoryAsync();
        var centimeterId = await SeedUnitOfMeasureAsync("centimeter", "cm");
        var rollId = await SeedUnitOfMeasureAsync("roll", "roll");
        var ribbon = new RawMaterial { Name = "Satin Ribbon", Type = RawMaterialType.Packaging, CategoryId = await AddPackagingCategoryAsync(), BaseUnitId = centimeterId };

        var ribbonId = await CreateRepository().SaveAsync(ribbon, [Unit(rollId, 1000m)], [new BrandPriceEntry(null, null, rollId, 1000m, null, 45m)], addIns: null, Cancellation);

        var saved = await CreateRepository().GetByIdAsync(ribbonId, Cancellation);
        saved!.BaseUnit!.Abbreviation.Should().Be("cm");
        saved.Units.Should().ContainSingle().Which.BaseUnitsPerUnit.Should().Be(1000m);
        saved.CostPerBaseUnit.Should().Be(0.045m, "₱45 a 1,000 cm roll");
    }

    [Test]
    public async Task A_new_made_ingredient_is_saved_with_its_sub_assembly_and_add_ins_and_costed_from_them()
    {
        var categoryId = await SeedCategoryAsync();
        var madeCategoryId = await MadeCategoryIdAsync();
        var repository = CreateRepository();
        var sugarId = await repository.SaveAsync(PurchasedIngredient("Sugar", categoryId), [], [BrandPriceEntry.PerBaseUnit(null, 0.09m)], addIns: null, Cancellation);
        var vanillaId = await repository.SaveAsync(PurchasedIngredient("Vanilla", categoryId), [], [BrandPriceEntry.PerBaseUnit(null, 0.9m)], addIns: null, Cancellation);
        var recipeId = await AddRecipeAsync("Syrup Base", [(sugarId, 1000m)]);

        var syrupId = await repository.SaveAsync(MadeIngredient("Simple Syrup", madeCategoryId, 20m, recipeId), [], brandPrices: null, [(vanillaId, 100m)], Cancellation);

        (await repository.GetByIdAsync(syrupId, Cancellation))!.CostPerBaseUnit
            .Should().Be(RawMaterialRules.StoredCost(180m / 880m), "₱90 of sugar and ₱90 of vanilla over the 880 g left of 1,100 g after 20% weight loss");
        (await CreateBomRepository().GetForIngredientAsync(syrupId, Cancellation)).Select(l => (l.ComponentIngredientId, l.Grams, l.IsAddIn))
            .Should().Equal((sugarId, 1000m, false), (vanillaId, 100m, true));
    }

    [Test]
    public async Task Nothing_is_saved_when_the_bom_is_rejected_after_the_material_and_its_units()
    {
        var categoryId = await SeedCategoryAsync();
        var madeCategoryId = await MadeCategoryIdAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var pieceId = await SeedUnitOfMeasureAsync("piece", "pc");
        var repository = CreateRepository();
        var boxId = await repository.SaveAsync(
            new RawMaterial { Name = "Cake Box", Type = RawMaterialType.Packaging, CategoryId = await AddPackagingCategoryAsync(), BaseUnitId = pieceId },
            [], brandPrices: null, addIns: null, Cancellation);

        var eggId = await repository.SaveAsync(PurchasedIngredient("Egg", categoryId), [], brandPrices: null, addIns: null, Cancellation);
        var recipeId = await AddRecipeAsync("Custard Base", [(eggId, 100m)]);

        var act = () => repository.SaveAsync(MadeIngredient("Custard", madeCategoryId, 0m, recipeId), [Unit(bagId, 25000m)], brandPrices: null, [(boxId, 1m)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("'Cake Box' is packaging*");
        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterials.Select(m => m.Name).OrderBy(n => n).ToListAsync(Cancellation)).Should().Equal("Cake Box", "Egg");
        (await dbContext.RawMaterialUnits.AnyAsync(Cancellation)).Should().BeFalse();
    }

    [Test]
    public async Task Two_suppliers_can_sell_it_in_bags_of_different_sizes_typed_in_kilograms()
    {
        var categoryId = await SeedCategoryAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var kilogramId = await SeedUnitOfMeasureAsync("kilogram", "kg");
        var millA = await SupplierIdAsync("Mill A");
        var millB = await SupplierIdAsync("Mill B");
        var repository = CreateRepository();

        var flourId = await repository.SaveAsync(
            PurchasedIngredient("Flour", categoryId), [],
            [new BrandPriceEntry(millA, "Gold", bagId, 25m, kilogramId, 1250m), new BrandPriceEntry(millB, "Gold", bagId, 20m, kilogramId, 1100m)],
            addIns: null, Cancellation);

        var flour = await repository.GetByIdAsync(flourId, Cancellation);
        flour!.Units.Should().BeEmpty("a bag is each price's own, not an alternative unit");
        flour.CostPerBaseUnit.Should().Be(0.055m, "the dearest: ₱1,100 a 20 kg bag, over ₱1,250 a 25 kg one");
        await using var dbContext = CreateDbContext();
        var prices = await dbContext.RawMaterialBrandPrices.AsNoTracking().ToListAsync(Cancellation);
        prices.Select(p => (p.SupplierId, p.BaseUnitsPerPack, p.ContentsQuantity, p.ContentsUnitId))
            .Should().BeEquivalentTo([((int?)millA, 25000m, 25m, (int?)kilogramId), ((int?)millB, 20000m, 20m, (int?)kilogramId)]);
    }

    [Test]
    public async Task The_same_supplier_brand_and_pack_twice_is_rejected_naming_them_but_another_size_of_it_is_not()
    {
        var categoryId = await SeedCategoryAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var millA = await SupplierIdAsync("Mill A");
        var repository = CreateRepository();

        var twice = () => repository.SaveAsync(
            PurchasedIngredient("Flour", categoryId), [],
            [new BrandPriceEntry(millA, "Gold", bagId, 25000m, null, 1250m), new BrandPriceEntry(millA, " GOLD ", bagId, 25000m, null, 1200m)],
            addIns: null, Cancellation);

        await twice.Should().ThrowAsync<BusinessRuleException>().WithMessage("'Gold from Mill A' is priced twice*");
        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.RawMaterials.AnyAsync(Cancellation)).Should().BeFalse();
        }

        var flourId = await repository.SaveAsync(
            PurchasedIngredient("Flour", categoryId), [],
            [new BrandPriceEntry(millA, "Gold", bagId, 25000m, null, 1250m), new BrandPriceEntry(millA, "Gold", bagId, 20000m, null, 1000m)],
            addIns: null, Cancellation);
        (await repository.GetByIdAsync(flourId, Cancellation))!.CostPerBaseUnit.Should().Be(0.05m);
    }

    [Test]
    public async Task An_update_renames_corrects_a_multiplier_removes_a_unit_and_adds_one_and_no_price_moves()
    {
        var categoryId = await SeedCategoryAsync();
        var madeCategoryId = await MadeCategoryIdAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var packId = await SeedUnitOfMeasureAsync("pack", "pack");
        var cupId = await SeedUnitOfMeasureAsync("cup", "cup");
        var repository = CreateRepository();
        var sugarId = await repository.SaveAsync(PurchasedIngredient("Sugar", categoryId), [Unit(bagId, 1000m), Unit(packId, 500m)], [new BrandPriceEntry(null, null, bagId, 1000m, null, 90m)], addIns: null, Cancellation);
        var bag = (await repository.GetByIdAsync(sugarId, Cancellation))!.Units.Single(u => u.UnitOfMeasureId == bagId);
        var syrupId = await repository.SaveAsync(
            MadeIngredient("Simple Syrup", madeCategoryId, 0m, await AddRecipeAsync("Syrup Base", [(sugarId, 1000m)])), [], brandPrices: null, addIns: null, Cancellation);

        // The bag really holds 900 g; the pack goes and a cup comes in.
        await repository.SaveAsync(
            PurchasedIngredient("Refined Sugar", categoryId, sugarId), [Unit(bagId, 900m, bag.Id), Unit(cupId, 200m)], brandPrices: null, addIns: null, Cancellation);

        var sugar = await repository.GetByIdAsync(sugarId, Cancellation);
        sugar!.Name.Should().Be("Refined Sugar");
        sugar.Units.Select(u => (u.Id == bag.Id, u.UnitOfMeasureId, u.BaseUnitsPerUnit)).Should().Equal((true, bagId, 900m), (false, cupId, 200m));
        sugar.CostPerBaseUnit.Should().Be(0.09m, "the price's bag holds the 1,000 g typed with it, whatever the unit says");
        (await CreateBomRepository().GetForIngredientAsync(syrupId, Cancellation)).Single().Grams.Should().Be(1000m, "a recipe line is in grams, whatever a bag holds");
        (await repository.GetByIdAsync(syrupId, Cancellation))!.CostPerBaseUnit.Should().Be(0.09m);
    }

    [Test]
    public async Task Removing_the_unit_a_price_is_bought_in_keeps_the_price()
    {
        var categoryId = await SeedCategoryAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var repository = CreateRepository();
        var flourId = await repository.SaveAsync(
            PurchasedIngredient("Flour", categoryId), [Unit(bagId, 25000m)], [new BrandPriceEntry(null, null, bagId, 25000m, null, 1250m)], addIns: null, Cancellation);

        await repository.SaveAsync(PurchasedIngredient("Bread Flour", categoryId, flourId), [], brandPrices: null, addIns: null, Cancellation);

        var flour = await repository.GetByIdAsync(flourId, Cancellation);
        flour!.Name.Should().Be("Bread Flour");
        flour.Units.Should().BeEmpty();
        flour.CostPerBaseUnit.Should().Be(0.05m, "the price's bag is its own");
    }

    [Test]
    public async Task The_units_are_checked_as_the_save_leaves_them()
    {
        var categoryId = await SeedCategoryAsync();
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var packId = await SeedUnitOfMeasureAsync("pack", "pack");
        var cupId = await SeedUnitOfMeasureAsync("cup", "cup");
        var repository = CreateRepository();

        // Any number of alternative units.
        var flourId = await repository.SaveAsync(
            PurchasedIngredient("Flour", categoryId), [Unit(bagId, 25000m), Unit(packId, 1000m), Unit(cupId, 120m)], brandPrices: null, addIns: null, Cancellation);
        (await repository.GetByIdAsync(flourId, Cancellation))!.Units.Should().HaveCount(3);

        // Saved units replaced, the bag by a new row: removals go first, so the one-row-per-unit check doesn't trip.
        await repository.SaveAsync(PurchasedIngredient("Flour", categoryId, flourId), [Unit(bagId, 50000m), Unit(cupId, 120m)], brandPrices: null, addIns: null, Cancellation);

        (await repository.GetByIdAsync(flourId, Cancellation))!.Units.Select(u => (u.UnitOfMeasureId, u.BaseUnitsPerUnit))
            .Should().Equal((bagId, 50000m), (cupId, 120m));
    }

    [Test]
    public async Task Saving_without_add_ins_leaves_a_made_ingredients_add_ins_alone()
    {
        var categoryId = await SeedCategoryAsync();
        var madeCategoryId = await MadeCategoryIdAsync();
        var repository = CreateRepository();
        var sugarId = await repository.SaveAsync(PurchasedIngredient("Sugar", categoryId), [], [BrandPriceEntry.PerBaseUnit(null, 0.09m)], addIns: null, Cancellation);
        var waterId = await repository.SaveAsync(PurchasedIngredient("Water", categoryId), [], brandPrices: null, addIns: null, Cancellation);
        var recipeId = await AddRecipeAsync("Syrup Base", [(sugarId, 1000m)]);
        var syrupId = await repository.SaveAsync(MadeIngredient("Simple Syrup", madeCategoryId, 20m, recipeId), [], brandPrices: null, [(waterId, 125m)], Cancellation);
        int addInId;
        await using (var dbContext = CreateDbContext())
        {
            addInId = await dbContext.IngredientAddInLines.Select(l => l.Id).SingleAsync(Cancellation);
        }

        await repository.SaveAsync(MadeIngredient("Simple Syrup", madeCategoryId, 10m, recipeId, syrupId), [], brandPrices: null, addIns: null, Cancellation);

        await using var check = CreateDbContext();
        (await check.IngredientAddInLines.SingleAsync(Cancellation)).Id.Should().Be(addInId, "the add-in wasn't replaced");
        (await repository.GetByIdAsync(syrupId, Cancellation))!.CostPerBaseUnit
            .Should().Be(RawMaterialRules.StoredCost(90m / 1012.5m), "recomputed from the recipe and add-in it kept: ₱90 over the 1,125 g less 10% weight loss");
    }
}
