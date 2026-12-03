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
/// Settings → Suppliers: added, read by name and renamed, a renamed one renamed on every price that names it, since prices
/// hold it by id; and deleted only while no price, price history entry or Basis names it.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class SupplierPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private SupplierRepository CreateRepository() => new(CreateDbContextFactory());

    private RawMaterialRepository CreateMaterialRepository() => new(CreateDbContextFactory());

    private async Task<int> AddCategoryAsync()
    {
        await using var dbContext = CreateDbContext();
        var category = new RawMaterialCategory { Name = "Dry goods" };
        dbContext.RawMaterialCategories.Add(category);
        await dbContext.SaveChangesAsync(Cancellation);
        return category.Id;
    }

    [Test]
    public async Task Suppliers_are_added_read_by_name_and_renamed()
    {
        var mill = new Supplier { Name = "Mill A" };
        await CreateRepository().AddAsync(mill, Cancellation);
        await CreateRepository().AddAsync(new Supplier { Name = "Divisoria Trading" }, Cancellation);

        (await CreateRepository().GetAllAsync(Cancellation)).Select(s => s.Name).Should().Equal("Divisoria Trading", "Mill A");

        await CreateRepository().UpdateAsync(new Supplier { Id = mill.Id, Name = "Mill A Corporation" }, Cancellation);
        (await CreateRepository().GetAllAsync(Cancellation)).Select(s => (s.Id, s.Name)).Should().Contain((mill.Id, "Mill A Corporation"));
    }

    [Test]
    public async Task A_name_is_a_suppliers_own_in_any_case()
    {
        await CreateRepository().AddAsync(new Supplier { Name = "Mill A" }, Cancellation);

        var act = () => CreateRepository().AddAsync(new Supplier { Name = "MILL A" }, Cancellation);

        await act.Should().ThrowAsync<DbUpdateException>("the name's column ignores case");
    }

    [Test]
    public async Task A_supplier_a_price_its_history_or_a_Basis_names_isnt_deleted_and_the_refusal_says_what_names_it()
    {
        var categoryId = await AddCategoryAsync();
        var millId = await SupplierIdAsync("Mill A");
        var material = new RawMaterial { Name = "Flour", CategoryId = categoryId, Source = RawMaterialSource.Purchased, PreferredSupplierId = millId };
        var flourId = await CreateMaterialRepository().SaveAsync(
            material, [], [BrandPriceEntry.PerBaseUnit("Gold", 0.05m, millId), BrandPriceEntry.PerBaseUnit("Silver", 0.04m, millId)], addIns: null, Cancellation);

        var act = () => CreateRepository().DeleteAsync(millId, Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("'Mill A' is the supplier of 2 prices, 1 price history entry and 1 material's Basis. Rename it*");
        (await CreateRepository().GetAllAsync(Cancellation)).Should().ContainSingle();

        // Its prices gone, the history and the Basis still name it.
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.RawMaterialBrandPrices.Where(p => p.RawMaterialId == flourId).ExecuteDeleteAsync(Cancellation);
        }

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("'Mill A' is the supplier of 1 price history entry and 1 material's Basis.*");
    }

    [Test]
    public async Task A_supplier_nothing_names_is_deleted()
    {
        var millId = await SupplierIdAsync("Mill A");

        await CreateRepository().DeleteAsync(millId, Cancellation);

        (await CreateRepository().GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_material_naming_a_supplier_deleted_since_it_was_picked_isnt_saved_and_says_why()
    {
        // Added from a form's Supplier cell, then deleted in Settings before the form was saved: nothing saved named it,
        // so the delete wasn't refused.
        var categoryId = await AddCategoryAsync();
        var goneId = await SupplierIdAsync("New Mill");
        await CreateRepository().DeleteAsync(goneId, Cancellation);
        const string Refusal = "A supplier picked here, on a price or in Basis, has been deleted in Settings → Suppliers. Pick another, or leave it empty.";

        var onAPrice = () => CreateMaterialRepository().SaveAsync(
            new RawMaterial { Name = "Flour", CategoryId = categoryId, Source = RawMaterialSource.Purchased },
            [], [BrandPriceEntry.PerBaseUnit("Gold", 0.05m, goneId)], addIns: null, Cancellation);
        var inBasis = () => CreateMaterialRepository().SaveAsync(
            new RawMaterial { Name = "Flour", CategoryId = categoryId, Source = RawMaterialSource.Purchased, PreferredSupplierId = goneId, PreferredBrand = "Gold" },
            [], [BrandPriceEntry.PerBaseUnit("Gold", 0.05m)], addIns: null, Cancellation);

        await onAPrice.Should().ThrowAsync<BusinessRuleException>().WithMessage(Refusal);
        await inBasis.Should().ThrowAsync<BusinessRuleException>().WithMessage(Refusal);
        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterials.CountAsync(Cancellation)).Should().Be(0);
    }

    [Test]
    public async Task A_renamed_supplier_is_still_the_Basis_and_the_saved_prices_supplier()
    {
        var categoryId = await AddCategoryAsync();
        var millA = await SupplierIdAsync("Mill A");
        var millB = await SupplierIdAsync("Mill B");
        var material = new RawMaterial { Name = "Flour", CategoryId = categoryId, Source = RawMaterialSource.Purchased, PreferredSupplierId = millA, PreferredBrand = "Gold" };
        var flourId = await CreateMaterialRepository().SaveAsync(
            material, [], [BrandPriceEntry.PerBaseUnit("Gold", 0.05m, millA), BrandPriceEntry.PerBaseUnit("Gold", 0.06m, millB)], addIns: null, Cancellation);

        await CreateRepository().UpdateAsync(new Supplier { Id = millA, Name = "Mill A Corporation" }, Cancellation);

        var flour = await CreateMaterialRepository().GetByIdAsync(flourId, Cancellation);
        flour!.PreferredSupplierId.Should().Be(millA);
        flour.CostPerBaseUnit.Should().Be(0.05m, "Gold from Mill A, picked in Basis, though Mill B's is dearer");
        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterialBrandPrices.OrderBy(p => p.Id).Select(p => p.SupplierId).ToListAsync(Cancellation)).Should().Equal(millA, millB);
    }
}
