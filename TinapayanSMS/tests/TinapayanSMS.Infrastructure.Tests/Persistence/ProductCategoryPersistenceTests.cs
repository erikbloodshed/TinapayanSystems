using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Infrastructure.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Infrastructure.Tests.Persistence;

/// <summary>
/// The product categories as they're kept: a product's save adds its category, filed under the name as stored; the
/// Settings table's Save renames a category's products with it and leaves a deleted one's uncategorized, refusing a
/// name twice in any case; and the categories products were in before the table are added as the migrations are applied.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductCategoryPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductCategoryRepository Categories() => new(CreateDbContextFactory());

    [Test]
    public async Task A_products_save_adds_its_category_and_files_it_under_the_name_as_stored()
    {
        var products = new ProductRepository(CreateDbContextFactory());

        var first = await products.SaveAsync(new Product { Code = "COO-001", Name = "Polvoron", Category = " Cookies ", Unit = "pc", Price = 8m }, Cancellation);
        var second = await products.SaveAsync(new Product { Code = "COO-002", Name = "Otap", Category = "cookies", Unit = "pc", Price = 10m }, Cancellation);

        (await Categories().GetAllAsync(Cancellation)).Select(c => c.Name).Should().Equal("Cookies");
        (await products.GetAsync(first, Cancellation))!.Category.Should().Be("Cookies");
        (await products.GetAsync(second, Cancellation))!.Category.Should().Be("Cookies");
    }

    [Test]
    public async Task The_tables_save_renames_a_categorys_products_and_leaves_a_deleted_ones_uncategorized()
    {
        var (pandesal, ensaymada, _, _) = await AddBusinessAsync();
        var categories = Categories();
        var stored = await categories.GetAllAsync(Cancellation);
        var breads = stored.Single(c => c.Name == "Breads");
        var pastries = stored.Single(c => c.Name == "Pastries");

        await categories.SaveAsync(
            new LookupTableChanges<ProductCategory>(
                [new ProductCategory { Name = " Cakes ", CodeFormat = " CAK-### " }],
                [new ProductCategory { Id = breads.Id, Name = "Bread", CodeFormat = "BRD-####" }],
                [pastries.Id]),
            Cancellation);

        (await categories.GetAllAsync(Cancellation)).Select(c => (c.Name, c.CodeFormat)).Should().Equal(("Bread", "BRD-####"), ("Cakes", "CAK-###"));
        await using var dbContext = CreateDbContext();
        var filed = await dbContext.Products.ToDictionaryAsync(p => p.Id, p => p.Category, Cancellation);
        (filed[pandesal.Id], filed[ensaymada.Id]).Should().Be(("Bread", (string?)null));
    }

    [Test]
    public async Task A_name_another_category_has_in_any_case_is_refused_in_words()
    {
        await AddBusinessAsync();
        var categories = Categories();

        var added = () => categories.SaveAsync(new LookupTableChanges<ProductCategory>([new ProductCategory { Name = "breads" }], [], []), Cancellation);
        var picked = () => categories.AddAsync(new ProductCategory { Name = "PASTRIES" }, Cancellation);

        await added.Should().ThrowAsync<BusinessRuleException>().WithMessage("There is already a category named 'breads'. Each category needs a name of its own.");
        await picked.Should().ThrowAsync<BusinessRuleException>().WithMessage("There is already a category named 'PASTRIES'. Each category needs a name of its own.");
    }

    [Test]
    public async Task The_categories_products_were_in_before_the_table_are_added_once()
    {
        await using var dbContext = CreateDbContext();
        dbContext.Products.AddRange(
            new Product { Code = "PAN-001", Name = "Pandesal", Category = "Breads" },
            new Product { Code = "PAN-002", Name = "Monay", Category = "breads" },
            new Product { Code = "PAS-001", Name = "Ensaymada", Category = "Pastries" },
            new Product { Code = "DRK-001", Name = "Bottled Water" });
        await dbContext.SaveChangesAsync(Cancellation);

        await ProductCategoryBackfill.RunAsync(dbContext, Cancellation);
        await ProductCategoryBackfill.RunAsync(dbContext, Cancellation);

        // Breads and breads are one category, in whichever case came first.
        (await Categories().GetAllAsync(Cancellation)).Select(c => c.Name.ToUpperInvariant()).Should().Equal("BREADS", "PASTRIES");
    }
}
