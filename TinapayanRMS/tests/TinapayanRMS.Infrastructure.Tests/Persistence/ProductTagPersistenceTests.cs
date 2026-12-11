using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// Product tags: any number on a product, each carried once, written as a whole (SetTagsAsync); deleting a tag takes it off
/// its products, and deleting a product for good takes its tags off it.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class ProductTagPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductTagRepository CreateRepository() => new(CreateDbContextFactory());

    private async Task<int> AddTagAsync(string name)
    {
        var tag = new ProductTag { Name = name };
        await CreateRepository().AddAsync(tag, Cancellation);
        return tag.Id;
    }

    private async Task<IReadOnlyList<(int ProductId, int TagId)>> LinksAsync() =>
        [.. (await CreateRepository().GetLinksAsync(Cancellation)).Select(l => (l.ProductId, l.TagId))];

    [Test]
    public async Task Tags_are_added_read_by_name_and_renamed()
    {
        var holidayId = await AddTagAsync("Holiday");
        await AddTagAsync("Best seller");

        (await CreateRepository().GetAllAsync(Cancellation)).Select(t => t.Name).Should().Equal("Best seller", "Holiday");

        await CreateRepository().UpdateAsync(new ProductTag { Id = holidayId, Name = "Christmas" }, Cancellation);
        (await CreateRepository().GetAllAsync(Cancellation)).Select(t => (t.Id, t.Name)).Should().Contain((holidayId, "Christmas"));
    }

    [Test]
    public async Task A_name_is_a_tags_own_in_any_case()
    {
        await AddTagAsync("Holiday");

        var act = () => AddTagAsync("HOLIDAY");

        await act.Should().ThrowAsync<DbUpdateException>("the column's collation ignores case");
    }

    [Test]
    public async Task A_products_tags_are_set_as_a_whole_each_once_leaving_out_a_tag_deleted_since()
    {
        var pandesalId = await AddProductAsync("Pandesal");
        var ensaymadaId = await AddProductAsync("Ensaymada");
        var holidayId = await AddTagAsync("Holiday");
        var bestSellerId = await AddTagAsync("Best seller");
        var giftId = await AddTagAsync("Gift");
        await CreateRepository().SetTagsAsync(ensaymadaId, [giftId], Cancellation);

        await CreateRepository().SetTagsAsync(pandesalId, [holidayId, bestSellerId, holidayId, 999_999], Cancellation);
        (await LinksAsync()).Should().BeEquivalentTo([(pandesalId, holidayId), (pandesalId, bestSellerId), (ensaymadaId, giftId)]);

        await CreateRepository().SetTagsAsync(pandesalId, [giftId], Cancellation);
        (await LinksAsync()).Should().BeEquivalentTo([(pandesalId, giftId), (ensaymadaId, giftId)], "the tags it had are replaced, another product's left alone");

        await CreateRepository().SetTagsAsync(pandesalId, [], Cancellation);
        (await LinksAsync()).Should().Equal((ensaymadaId, giftId));
    }

    [Test]
    public async Task Deleting_a_tag_takes_it_off_its_products_and_a_product_deleted_for_good_takes_its_tags_off()
    {
        var pandesalId = await AddProductAsync("Pandesal");
        var ensaymadaId = await AddProductAsync("Ensaymada");
        var holidayId = await AddTagAsync("Holiday");
        var giftId = await AddTagAsync("Gift");
        await CreateRepository().SetTagsAsync(pandesalId, [holidayId, giftId], Cancellation);
        await CreateRepository().SetTagsAsync(ensaymadaId, [holidayId], Cancellation);

        await CreateRepository().DeleteAsync(holidayId, Cancellation);
        (await LinksAsync()).Should().Equal((pandesalId, giftId));

        var products = new ProductRepository(CreateDbContextFactory());
        await products.DeleteAsync(pandesalId, Cancellation);
        (await LinksAsync()).Should().Equal([(pandesalId, giftId)], "a product in the Deleted folder keeps its tags, to be restored with them");
        await products.DeletePermanentlyAsync(pandesalId, Cancellation);
        (await LinksAsync()).Should().BeEmpty();
        (await CreateRepository().GetAllAsync(Cancellation)).Select(t => t.Name).Should().Equal("Gift");
    }

    [Test]
    public async Task A_clone_and_a_variant_carry_their_sources_tags()
    {
        var holidayId = await AddTagAsync("Holiday");
        var pandesalId = await AddProductAsync("Pandesal");
        await CreateRepository().SetTagsAsync(pandesalId, [holidayId], Cancellation);

        var cloneId = await new ProductCloner(CreateDbContextFactory()).CloneAsync(pandesalId, "Pandesal Mini", Cancellation);
        var variantId = await new ProductCloner(CreateDbContextFactory()).CreateVariantAsync(pandesalId, "Pandesal Ube", Cancellation);

        (await LinksAsync()).Should().BeEquivalentTo([(pandesalId, holidayId), (cloneId, holidayId), (variantId, holidayId)]);
    }

    [Test]
    public async Task Tags_added_to_several_products_join_the_ones_each_carries_once_leaving_out_a_tag_deleted_since()
    {
        var pandesalId = await AddProductAsync("Pandesal");
        var bibingkaId = await AddProductAsync("Bibingka");
        var holidayId = await AddTagAsync("Holiday");
        var giftId = await AddTagAsync("Gift");
        await CreateRepository().SetTagsAsync(bibingkaId, [holidayId], Cancellation);

        await CreateRepository().AddLinksAsync([pandesalId, bibingkaId, bibingkaId], [holidayId, giftId, 999_999], Cancellation);

        (await LinksAsync()).Should().BeEquivalentTo(
            [(pandesalId, holidayId), (pandesalId, giftId), (bibingkaId, holidayId), (bibingkaId, giftId)],
            "each carries each tag once, the one it had kept");
    }

    [Test]
    public async Task Tags_taken_off_several_products_leave_their_other_tags_and_other_products_alone()
    {
        var pandesalId = await AddProductAsync("Pandesal");
        var bibingkaId = await AddProductAsync("Bibingka");
        var ensaymadaId = await AddProductAsync("Ensaymada");
        var holidayId = await AddTagAsync("Holiday");
        var giftId = await AddTagAsync("Gift");
        await CreateRepository().AddLinksAsync([pandesalId, bibingkaId, ensaymadaId], [holidayId, giftId], Cancellation);

        await CreateRepository().RemoveLinksAsync([pandesalId, bibingkaId], [holidayId], Cancellation);

        (await LinksAsync()).Should().BeEquivalentTo([(pandesalId, giftId), (bibingkaId, giftId), (ensaymadaId, holidayId), (ensaymadaId, giftId)]);
        (await CreateRepository().GetAllAsync(Cancellation)).Should().HaveCount(2, "the tag itself stays");
    }
}
