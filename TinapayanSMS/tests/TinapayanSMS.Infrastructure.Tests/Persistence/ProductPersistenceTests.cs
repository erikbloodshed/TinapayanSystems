using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Infrastructure.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Infrastructure.Tests.Persistence;

/// <summary>
/// Products as they're kept: tidied as they're saved, a code and a name each once ignoring case, listed by category then
/// name, and deleted with the prices customers had for them.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductRepository Products() => new(CreateDbContextFactory());

    [Test]
    public async Task A_product_is_saved_tidied_and_read_back_as_it_was_given()
    {
        var products = Products();

        var id = await products.SaveAsync(
            new Product { Code = " PAN-001 ", Name = "  Pandesal", Category = "  ", Unit = " pc ", Price = 5.25m, IsVatable = false, RmsProductId = 7, Notes = " Baked at 4 " },
            Cancellation);

        var saved = (await products.GetAsync(id, Cancellation))!;
        saved.Should().BeEquivalentTo(
            new { Code = "PAN-001", Name = "Pandesal", Category = (string?)null, Unit = "pc", Price = 5.25m, IsVatable = false, IsActive = true, RmsProductId = (int?)7, Notes = "Baked at 4" });
    }

    [Test]
    public async Task A_code_or_a_name_another_product_has_is_refused_in_words()
    {
        await AddProductAsync("PAN-001", "Pandesal", 5m);
        var products = Products();

        var sameCode = () => products.SaveAsync(new Product { Code = "pan-001", Name = "Pan de Coco", Price = 8m }, Cancellation);
        var sameName = () => products.SaveAsync(new Product { Code = "PAN-002", Name = "PANDESAL", Price = 5m }, Cancellation);

        await sameCode.Should().ThrowAsync<BusinessRuleException>().WithMessage("Another product has the code pan-001*");
        await sameName.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's a product named PANDESAL already*");
    }

    [Test]
    public async Task The_products_are_listed_by_category_then_name()
    {
        await AddProductAsync("PAS-002", "Spanish Bread", 12m, "Pastries");
        await AddProductAsync("PAN-002", "Pan de Coco", 8m);
        await AddProductAsync("PAS-001", "Ensaymada", 35m, "Pastries");
        await AddProductAsync("PAN-001", "Pandesal", 5m);

        var names = (await Products().GetAllAsync(Cancellation)).Select(p => (p.Category, p.Name));

        names.Should().Equal(("Breads", "Pan de Coco"), ("Breads", "Pandesal"), ("Pastries", "Ensaymada"), ("Pastries", "Spanish Bread"));
    }

    [Test]
    public async Task A_deleted_product_takes_the_customers_prices_for_it_and_one_already_gone_is_no_failure()
    {
        var (pandesal, ensaymada, business, _) = await AddShopAsync();
        var products = Products();

        await products.DeleteAsync(pandesal.Id, Cancellation);
        await products.DeleteAsync(pandesal.Id, Cancellation);

        await using var dbContext = CreateDbContext();
        (await dbContext.CustomerPrices.CountAsync(p => p.CustomerId == business.Id, Cancellation)).Should().Be(0);
        (await products.GetAllAsync(Cancellation)).Select(p => p.Id).Should().Equal(ensaymada.Id);
    }

    [Test]
    public async Task Saving_a_product_deleted_on_another_pc_says_so()
    {
        var pandesal = await AddProductAsync("PAN-001", "Pandesal", 5m);
        var products = Products();
        var mine = (await products.GetAsync(pandesal.Id, Cancellation))!;
        await products.DeleteAsync(pandesal.Id, Cancellation);

        mine.Price = 6m;
        var save = () => products.SaveAsync(mine, Cancellation);

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("That product is no longer there*");
    }
}
