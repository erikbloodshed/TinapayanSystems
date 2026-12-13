using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.Products;

/// <summary>
/// A section's tab dragged onto another of its role's on the Recipe Structure (ProductRecipe.MoveRecipeTab): it takes that
/// one's place, as one undo step, Save keeps the order (ProductSubRecipeUsage.SortOrder), and a tab of another role
/// stays where its role puts it.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class ProductsStateTabOrderTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    /// <summary>Ensaymada: a dough, then two fillings, Ube saved before Cheese, saved and open in the form.</summary>
    private async Task<ProductForm> OpenTwoFillingsAsync()
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1, isProductOwned: true);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2, isProductOwned: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var ubeId = await AddIngredientAsync("Ube Halaya", costPerGram: 0.2m);
        var cheeseId = await AddIngredientAsync("Cheese", costPerGram: 0.3m);
        var productId = await AddProductAsync("Ensaymada");
        await SaveRecipeAsync(productId, new RecipeDraft(
            [
                new NewSubRecipeDraft(doughRoleId, [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 50m),
                new NewSubRecipeDraft(fillingRoleId, [(ubeId, 200m)], UsageAuthoredField.WeightPerPiece, 10m, SectionName: "Ube"),
                new NewSubRecipeDraft(fillingRoleId, [(cheeseId, 100m)], UsageAuthoredField.WeightPerPiece, 5m, SectionName: "Cheese"),
            ],
            []));

        return await OpenAsync();
    }

    private async Task<ProductForm> OpenAsync()
    {
        var state = ProductsViews.Create(CreateDbContextFactory(), CreateUnitOfWork()).Form!;
        await state.LoadCommand.ExecuteAsync();
        state.Pick(state.Products.Single());
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.Recipe.UsageEdits.Count == 3, () => $"ready={state.AreDetailsReady}, sections={state.Recipe.UsageEdits.Count}");
        return state;
    }

    private static SubRecipeRecipeTab Tab(ProductForm state, string header) =>
        state.Recipe.RecipeTabs.OfType<SubRecipeRecipeTab>().Single(t => t.Header == header);

    private static IEnumerable<string> Headers(ProductForm state) => state.Recipe.RecipeTabs.Select(t => t.Header);

    [Test]
    public Task A_tab_dragged_onto_another_of_its_role_takes_its_place_and_Save_keeps_the_order() => UiThread.RunAsync(async () =>
    {
        var state = await OpenTwoFillingsAsync();
        Headers(state).Should().Equal("Dough", "Filling: Ube", "Filling: Cheese", "Packaging");

        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Cheese"), Tab(state, "Filling: Ube"));

        Headers(state).Should().Equal("Dough", "Filling: Cheese", "Filling: Ube", "Packaging");
        state.History.IsDirty.Should().BeTrue();
        await state.SaveCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.AreDetailsReady && !state.History.IsDirty, () => $"ready={state.AreDetailsReady}, dirty={state.History.IsDirty}");
        state.ErrorMessage.Should().BeNull();

        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.ProductSubRecipeUsages.Include(u => u.SubRecipe).Where(u => u.SortOrder > 0).OrderBy(u => u.SortOrder).Select(u => u.SubRecipe!.SectionName).ToListAsync(Cancellation))
                .Should().Equal("Cheese", "Ube");
        }

        var reopened = await OpenAsync();
        Headers(reopened).Should().Equal("Dough", "Filling: Cheese", "Filling: Ube", "Packaging");
        reopened.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task Undo_puts_the_tabs_back_with_nothing_left_to_save() => UiThread.RunAsync(async () =>
    {
        var state = await OpenTwoFillingsAsync();
        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Ube"), Tab(state, "Filling: Cheese"));
        Headers(state).Should().Equal("Dough", "Filling: Cheese", "Filling: Ube", "Packaging");

        state.TryUndo().Should().BeTrue();

        Headers(state).Should().Equal("Dough", "Filling: Ube", "Filling: Cheese", "Packaging");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task A_tab_dragged_back_where_it_was_leaves_nothing_to_save() => UiThread.RunAsync(async () =>
    {
        var state = await OpenTwoFillingsAsync();

        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Cheese"), Tab(state, "Filling: Ube"));
        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Ube"), Tab(state, "Filling: Cheese"));

        Headers(state).Should().Equal("Dough", "Filling: Ube", "Filling: Cheese", "Packaging");
        state.Recipe.UsageEdits.Select(u => u.SortOrder).Should().Equal(0, 0, 0);
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task A_version_put_back_has_its_order() => UiThread.RunAsync(async () =>
    {
        var state = await OpenTwoFillingsAsync();
        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Cheese"), Tab(state, "Filling: Ube"));
        await SaveAsync(state);
        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Ube"), Tab(state, "Filling: Cheese"));
        await SaveAsync(state);
        Headers(state).Should().Equal("Dough", "Filling: Ube", "Filling: Cheese", "Packaging");
        state.SelectedDetailsTab = ProductForm.HistoryTab;
        await Settle.UntilAsync(state, () => state.VersionHistory.Rows.Count == 3, () => $"rows={state.VersionHistory.Rows.Count}, error={state.ErrorMessage}");

        // Newest first: the one before the last Save is Cheese's first.
        state.VersionHistory.SelectedRow = state.VersionHistory.Rows[1];
        await state.VersionHistory.RestoreCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        Headers(state).Should().Equal("Dough", "Filling: Cheese", "Filling: Ube", "Packaging");
        state.History.IsDirty.Should().BeTrue();
    });

    private static async Task SaveAsync(ProductForm state)
    {
        await state.SaveCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.AreDetailsReady && !state.History.IsDirty, () => $"ready={state.AreDetailsReady}, dirty={state.History.IsDirty}, error={state.ErrorMessage}");
    }

    [Test]
    public Task A_tab_dragged_onto_one_of_another_role_stays_where_it_is() => UiThread.RunAsync(async () =>
    {
        var state = await OpenTwoFillingsAsync();

        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Cheese"), Tab(state, "Dough"));
        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Cheese"), state.Recipe.PackagingTab);

        Headers(state).Should().Equal("Dough", "Filling: Ube", "Filling: Cheese", "Packaging");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task The_tab_showing_stays_showing_as_it_moves() => UiThread.RunAsync(async () =>
    {
        var state = await OpenTwoFillingsAsync();
        state.Recipe.PickRecipeTab(Tab(state, "Filling: Cheese"));

        state.Recipe.MoveRecipeTab(Tab(state, "Filling: Cheese"), Tab(state, "Filling: Ube"));

        state.Recipe.SelectedRecipeTab!.Header.Should().Be("Filling: Cheese");
        state.UsageForm.EditingUsage!.Label.Should().Be("Cheese");
    });
}
