using AwesomeAssertions;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.Products;

/// <summary>
/// Product tags on the Products screen: the Tags box, its picks undone and saved with the product, a name typed in added at
/// once, and the list's tag filter, which shows a tag's products in their folders and follows the tags as they change. A
/// clone's tags are ProductTagPersistenceTests'.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class ProductsStateTagsTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_tag_picked_is_an_undo_step_and_Save_writes_the_products_tags() => UiThread.RunAsync(async () =>
    {
        var holidayId = await AddTagAsync("Holiday");
        var giftId = await AddTagAsync("Gift");
        var pandesalId = await SaveProductAsync("Pandesal");
        await TagAsync(pandesalId, holidayId);
        var state = await OpenedStateAsync(pandesalId);

        state.Draft.EditingTagIds.Should().Equal(holidayId);
        state.SaveCommand.CanExecute().Should().BeFalse("nothing is changed yet");

        PickTags(state, [holidayId, giftId]);
        state.SaveCommand.CanExecute().Should().BeTrue();
        await state.UndoCommand.ExecuteAsync();
        state.Draft.EditingTagIds.Should().Equal(holidayId);
        state.SaveCommand.CanExecute().Should().BeFalse("undone back to as saved");
        await state.RedoCommand.ExecuteAsync();
        state.Draft.EditingTagIds.Should().BeEquivalentTo([holidayId, giftId]);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await TagsOfAsync(pandesalId)).Should().BeEquivalentTo([holidayId, giftId]);
        state.Draft.EditingTagIds.Should().BeEquivalentTo([holidayId, giftId], "the form shows what was saved");
        state.SaveCommand.CanExecute().Should().BeFalse("what's saved is the new starting point");

        PickTags(state, []);
        state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        await state.RevertCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.AreDetailsReady, () => "reverted");
        state.Draft.EditingTagIds.Should().BeEquivalentTo([holidayId, giftId], "Revert puts back the tags as saved");
    });

    [Test]
    public Task A_name_typed_into_the_Tags_box_picks_the_tag_of_that_name_or_adds_one_and_a_new_product_saves_with_it() => UiThread.RunAsync(async () =>
    {
        var holidayId = await AddTagAsync("Holiday");
        var state = await LoadedStateAsync();

        (await state.View.AddTagAsync(" holiday ")).Id.Should().Be(holidayId, "a name in another case is the same tag");
        var bestSeller = await state.View.AddTagAsync("Best seller");
        state.View.Tags.Select(t => t.Name).Should().Equal("Best seller", "Holiday");

        state.Draft.EditingName = "Ensaymada";
        PickTags(state, [bestSeller.Id]);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await TagsOfAsync(state.SelectedProduct!.Id)).Should().Equal(bestSeller.Id);
    });

    [Test]
    public Task A_search_in_tags_shows_the_products_carrying_one_whose_name_holds_it_and_follows_the_tags() => UiThread.RunAsync(async () =>
    {
        var holidayId = await AddTagAsync("Holiday");
        var giftId = await AddTagAsync("Gift");
        var pandesalId = await SaveProductAsync("Pandesal");
        var bibingkaId = await SaveProductAsync("Bibingka");
        var ensaymadaId = await SaveProductAsync("Ensaymada");
        var oldBunId = await SaveProductAsync("Old Bun");
        await TagAsync(pandesalId, holidayId);
        await TagAsync(bibingkaId, holidayId, giftId);
        await TagAsync(oldBunId, holidayId);
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(oldBunId, Cancellation);
        var state = await LoadedStateAsync();
        var list = state.View.List;

        list.Filters.SearchBy = ProductSearchField.Tags;
        list.Filters.SearchPlaceholder.Should().Be("Search tags");
        list.SearchText = "holi";
        list.VisibleProducts.Select(p => p.Id).Should().BeEquivalentTo([pandesalId, bibingkaId], "a tag's name holds it, in any case");
        list.ProductTree.DeletedFolder.Children.Select(c => c.Title).Should().Equal(["Old Bun"], "the Deleted folder is searched too");

        // A product tagged since shows once the list reads the tags again; so does one whose tag is renamed to match.
        list.SearchText = "gift";
        list.VisibleProducts.Select(p => p.Id).Should().Equal(bibingkaId);
        await TagAsync(ensaymadaId, giftId);
        await state.LoadCommand.ExecuteAsync();
        list.VisibleProducts.Select(p => p.Id).Should().BeEquivalentTo([bibingkaId, ensaymadaId]);
        list.SearchText = "christmas";
        await new ProductTagRepository(CreateDbContextFactory()).UpdateAsync(new ProductTag { Id = holidayId, Name = "Christmas" }, Cancellation);
        await state.LoadCommand.ExecuteAsync();
        list.VisibleProducts.Select(p => p.Id).Should().BeEquivalentTo([pandesalId, bibingkaId]);

        // Back on products, the same text looks in the names.
        list.SearchText = "pan";
        list.Filters.SearchBy = ProductSearchField.Products;
        list.VisibleProducts.Select(p => p.Id).Should().Equal(pandesalId);
    });

    // As the Tags box picks: one undo step.
    private static void PickTags(ProductForm state, int[] ids) => ((IUndoRecorder)state).AsUndoStep(() => state.Draft.EditingTagIds = ids);

    private async Task<int> AddTagAsync(string name)
    {
        var tag = new ProductTag { Name = name };
        await new ProductTagRepository(CreateDbContextFactory()).AddAsync(tag, Cancellation);
        return tag.Id;
    }

    private async Task<int> AddCategoryAsync(string name)
    {
        var category = new ProductCategory { Name = name };
        await new ProductCategoryRepository(CreateDbContextFactory()).AddAsync(category, Cancellation);
        return category.Id;
    }

    private Task TagAsync(int productId, params int[] tagIds) =>
        new ProductTagRepository(CreateDbContextFactory()).SetTagsAsync(productId, tagIds, Cancellation);

    private async Task<IReadOnlyList<int>> TagsOfAsync(int productId) =>
        [.. (await new ProductTagRepository(CreateDbContextFactory()).GetLinksAsync(Cancellation)).Where(l => l.ProductId == productId).Select(l => l.TagId)];

    private Task<int> SaveProductAsync(string name, int? categoryId = null) =>
        new ProductRepository(CreateDbContextFactory()).SaveAsync(
            new Product { Name = name, CategoryId = categoryId, Stage = ProductStage.Production }, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);

    private async Task<ProductForm> LoadedStateAsync()
    {
        var state = ProductsViews.Create(CreateDbContextFactory(), CreateUnitOfWork()).Form!;
        await state.LoadCommand.ExecuteAsync();
        return state;
    }

    private async Task<ProductForm> OpenedStateAsync(int productId)
    {
        var state = await LoadedStateAsync();
        state.OpenRecord(productId);
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.SelectedProduct?.Id == productId, () => $"ready={state.AreDetailsReady}");
        return state;
    }
}
