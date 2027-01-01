using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// A product's folder in the Products list: a new product says where it goes, and only a move (dragging it to another
/// folder, IProductRepository.MoveAsync) changes a saved one's. Its category is its own, apart from its folder.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class ProductFilingPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductRepository CreateRepository() => new(CreateDbContextFactory());

    private async Task<ProductCategory> SeedCategoryAsync(string name)
    {
        var repository = new ProductCategoryRepository(CreateDbContextFactory());
        await repository.AddAsync(new ProductCategory { Name = name }, Cancellation);
        return (await repository.GetAllAsync(Cancellation)).Single(c => c.Name == name);
    }

    private Task<int> SaveNewAsync(string name, int? categoryId = null, int? folderId = null) =>
        CreateRepository().SaveAsync(
            new Product { Name = name, CategoryId = categoryId, FolderId = folderId }, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);

    private async Task<int> AddFolderAsync(string name)
    {
        var folder = new ProductFolder { Name = name };
        await new ProductFolderRepository(CreateDbContextFactory()).AddAsync(folder, Cancellation);
        return folder.Id;
    }

    [Test]
    public async Task MoveAsync_sets_the_folder_and_nothing_else_the_category_included()
    {
        var breads = await SeedCategoryAsync("Breads");
        var cakesFolderId = await AddFolderAsync("Cakes");
        var clock = new TestClock(new DateTime(2026, 10, 1, 9, 0, 0));
        var repository = new ProductRepository(CreateDbContextFactory(clock));
        var id = await repository.SaveAsync(
            new Product { Name = "Mamon", Description = "Soft chiffon cake", CategoryId = breads.Id, QuantityRequired = 6, CurrentPrice = 120m },
            recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);
        var before = (await repository.GetByIdAsync(id, Cancellation))!;

        clock.Advance(TimeSpan.FromHours(1));
        await repository.MoveAsync([new ProductMove(id, cakesFolderId)], Cancellation);

        var moved = (await repository.GetByIdAsync(id, Cancellation))!;
        moved.FolderId.Should().Be(cakesFolderId);
        moved.CategoryId.Should().Be(breads.Id, "a folder is not a category");
        moved.Category!.Name.Should().Be("Breads");
        moved.Name.Should().Be("Mamon");
        moved.Description.Should().Be("Soft chiffon cake");
        moved.QuantityRequired.Should().Be(6);
        moved.CurrentPrice.Should().Be(120m);
        before.UpdatedAt.Should().Be(clock.Now - TimeSpan.FromHours(1));
        moved.UpdatedAt.Should().Be(clock.Now, "a move is a change to the product");
    }

    [Test]
    public async Task MoveAsync_can_take_a_product_out_of_its_folder_to_the_top()
    {
        var breadsId = await AddFolderAsync("Breads");
        var id = await SaveNewAsync("Pandesal", folderId: breadsId);

        await CreateRepository().MoveAsync([new ProductMove(id, null)], Cancellation);

        var moved = (await CreateRepository().GetByIdAsync(id, Cancellation))!;
        moved.FolderId.Should().BeNull();
    }

    [Test]
    public async Task MoveAsync_rejects_a_nonexistent_product()
    {
        var act = () => CreateRepository().MoveAsync([new ProductMove(999_999, null)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task Saving_a_product_keeps_its_folder()
    {
        var breadsId = await AddFolderAsync("Breads");
        var id = await SaveNewAsync("Pandesal");
        await CreateRepository().MoveAsync([new ProductMove(id, breadsId)], Cancellation);

        // The form's Save holds no folder: the product is written as the form shows it, and stays where it was filed.
        await CreateRepository().SaveAsync(
            new Product { Id = id, Name = "Pandesal Special" }, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);
        await CreateRepository().UpdateAsync(new Product { Id = id, Name = "Pandesal Deluxe" }, Cancellation);

        var saved = (await CreateRepository().GetByIdAsync(id, Cancellation))!;
        saved.Name.Should().Be("Pandesal Deluxe");
        saved.FolderId.Should().Be(breadsId);
    }

    [Test]
    public async Task A_clone_and_a_variant_start_beside_their_source()
    {
        var breadsId = await AddFolderAsync("Breads");
        var sourceId = await SaveNewAsync("Chocolate Cake", folderId: breadsId);
        var looseId = await SaveNewAsync("Loose Loaf");
        var cloner = new ProductCloner(CreateDbContextFactory());

        var cloneId = await cloner.CloneAsync(sourceId, "Chocolate Cake Mini", Cancellation);
        var variantId = await cloner.CreateVariantAsync(sourceId, "Chocolate Cake Ube", Cancellation);
        var looseCloneId = await cloner.CloneAsync(looseId, "Loose Loaf Copy", Cancellation);

        var products = (await CreateRepository().GetAllAsync(Cancellation)).ToDictionary(p => p.Id, p => p.FolderId);
        (products[cloneId], products[variantId], products[looseCloneId]).Should().Be((breadsId, breadsId, (int?)null));
    }

    [Test]
    public async Task MoveAsync_moves_several_products_each_to_its_own_folder()
    {
        var breads = await SeedCategoryAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var breadsFolderId = await AddFolderAsync("Breads");
        var mamonId = await SaveNewAsync("Mamon", breads.Id);
        var pandesalId = await SaveNewAsync("Pandesal", breads.Id, breadsFolderId);
        var ensaymadaId = await SaveNewAsync("Ensaymada", breads.Id, breadsFolderId);

        await CreateRepository().MoveAsync(
            [new ProductMove(mamonId, cakesId), new ProductMove(pandesalId, null)], Cancellation);

        var products = (await CreateRepository().GetAllAsync(Cancellation)).ToDictionary(p => p.Id);
        products[mamonId].FolderId.Should().Be(cakesId);
        products[pandesalId].FolderId.Should().BeNull();
        products[ensaymadaId].FolderId.Should().Be(breadsFolderId, "it was not moved");
        products.Values.Should().OnlyContain(p => p.CategoryId == breads.Id);
    }

    [Test]
    public async Task MoveAsync_to_a_folder_that_no_longer_exists_is_refused_and_moves_nothing()
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveNewAsync("Mamon");
        var pandesalId = await SaveNewAsync("Pandesal");

        var act = () => CreateRepository().MoveAsync(
            [new ProductMove(mamonId, breadsId), new ProductMove(pandesalId, breadsId + 999)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("The folder to move it to no longer exists.");
        (await CreateRepository().GetAllAsync(Cancellation)).Should().OnlyContain(p => p.FolderId == null);
    }

    [Test]
    public async Task A_new_product_goes_in_the_folder_it_says_or_at_the_top_for_none_or_one_gone()
    {
        var breadsId = await AddFolderAsync("Breads");

        var filedId = await SaveNewAsync("Pandesal", folderId: breadsId);
        var looseId = await SaveNewAsync("Loose Loaf");
        var goneId = await SaveNewAsync("Ensaymada", folderId: breadsId + 999);

        var products = (await CreateRepository().GetAllAsync(Cancellation)).ToDictionary(p => p.Id, p => p.FolderId);
        products.Should().BeEquivalentTo(new Dictionary<int, int?> { [filedId] = breadsId, [looseId] = null, [goneId] = null });
    }

    [Test]
    public async Task A_row_written_outside_the_app_with_no_stage_gets_the_one_every_row_holds()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.ExecuteSqlRawAsync("INSERT INTO products (name, is_composite, includes_component_packaging) VALUES ('Pandesal', false, false)", Cancellation);
        await SaveNewAsync("Ensaymada", folderId: await AddFolderAsync("Breads"));

        (await dbContext.Database.SqlQueryRaw<string>("SELECT stage AS \"Value\" FROM products UNION ALL SELECT stage FROM product_folders").ToListAsync(Cancellation))
            .Should().Equal("Production", "Production", "Production");
    }

    [Test]
    public async Task MoveAsync_with_a_product_that_no_longer_exists_moves_none_of_the_others()
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveNewAsync("Mamon");

        var act = () => CreateRepository().MoveAsync(
            [new ProductMove(mamonId, breadsId), new ProductMove(999_999, null)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await CreateRepository().GetByIdAsync(mamonId, Cancellation))!.FolderId.Should().BeNull();
    }

    [Test]
    public async Task GetByIdsAsync_reads_only_the_products_asked_for()
    {
        var breads = await SeedCategoryAsync("Breads");
        var mamonId = await SaveNewAsync("Mamon");
        var pandesalId = await SaveNewAsync("Pandesal", breads.Id);
        await SaveNewAsync("Ensaymada");

        var read = await CreateRepository().GetByIdsAsync([pandesalId, mamonId, 999_999], Cancellation);

        read.Select(p => p.Name).Should().Equal("Mamon", "Pandesal");
        read.Single(p => p.Id == pandesalId).Category!.Name.Should().Be("Breads");
        (await CreateRepository().GetByIdsAsync([], Cancellation)).Should().BeEmpty();
    }
}
