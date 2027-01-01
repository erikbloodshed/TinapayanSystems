using AwesomeAssertions;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.Products;

/// <summary>When a section's tables start at their first line: another section shows, never the one still being typed into.</summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class SectionShownTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Another_sections_tab_or_another_product_starts_at_the_top() => UiThread.RunAsync(async () =>
    {
        var (state, houseId, _) = await OpenedAsync();
        var shown = new SectionShown();
        shown.IsAnother(state).Should().BeTrue("nothing was shown yet");
        shown.IsAnother(state).Should().BeFalse();

        state.Recipe.PickRecipeTab(state.Recipe.RecipeTabs.OfType<SubRecipeRecipeTab>().Last());
        shown.IsAnother(state).Should().BeTrue();
        shown.IsAnother(state).Should().BeFalse();

        // The same product read again keeps its place, and another's first section doesn't, though both link one recipe.
        state.Recipe.PickRecipeTab(state.Recipe.RecipeTabs.OfType<SubRecipeRecipeTab>().First());
        shown.IsAnother(state).Should().BeTrue();
        await state.LoadCommand.ExecuteAsync();
        shown.IsAnother(state).Should().BeFalse();
        state.Pick(state.Products.Single(p => p.Name == "Cream Roll"));
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.Recipe.UsageEdits.Count == 1, () => $"usage rows={state.Recipe.UsageEdits.Count}");
        state.UsageForm.EditingUsage!.SubRecipeId.Should().Be(houseId);
        shown.IsAnother(state).Should().BeTrue();
    });

    [Test]
    public Task A_new_section_keeps_its_place_as_its_saved() => UiThread.RunAsync(async () =>
    {
        var (state, _, flourId) = await OpenedAsync();
        var shown = new SectionShown();
        shown.IsAnother(state);
        await state.Recipe.AddUsageCommand.ExecuteAsync(UsageFormMode.New);
        shown.IsAnother(state).Should().BeTrue("a new one has the form");
        state.UsageForm.EditingUsageName = "Topping";
        var line = state.UsageForm.NewFormLine();
        line.IngredientId = flourId;
        line.Grams = 100m;
        state.UsageForm.FormLines.Add(line);
        state.UsageForm.TypeWeightPerPiece(10m);
        shown.IsAnother(state).Should().BeFalse("typed into");

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.UsageForm.EditingUsage!.Key.Should().BePositive("it has its saved id");
        shown.IsAnother(state).Should().BeFalse("it is the one being typed into");
        state.Recipe.PickRecipeTab(state.Recipe.RecipeTabs.OfType<SubRecipeRecipeTab>().First(t => t.Usage.Key != state.UsageForm.EditingUsage!.Key));
        shown.IsAnother(state).Should().BeTrue();
    });

    [Test]
    public Task A_new_products_section_keeps_its_place_as_the_product_is_first_saved() => UiThread.RunAsync(async () =>
    {
        var (opened, _, flourId) = await OpenedAsync();
        await opened.NewCommand.ExecuteAsync();
        var state = opened.View.Form!;
        state.EditingId.Should().Be(0);
        state.EditingName = "Pan de Coco";
        await state.Recipe.AddUsageCommand.ExecuteAsync(UsageFormMode.New);
        var line = state.UsageForm.NewFormLine();
        line.IngredientId = flourId;
        line.Grams = 100m;
        state.UsageForm.FormLines.Add(line);
        state.UsageForm.TypeWeightPerPiece(10m);
        var shown = new SectionShown();
        shown.IsAnother(state);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.EditingId.Should().BePositive();
        state.UsageForm.EditingUsage!.Key.Should().BePositive();
        shown.IsAnother(state).Should().BeFalse("it is the one being typed into");
    });

    [Test]
    public Task A_link_changed_to_another_recipe_starts_at_the_top() => UiThread.RunAsync(async () =>
    {
        var (state, houseId, _) = await OpenedAsync();
        state.Recipe.PickRecipeTab(state.Recipe.RecipeTabs.OfType<SubRecipeRecipeTab>().Single(t => t.Usage.SubRecipeId == houseId));
        var shown = new SectionShown();
        shown.IsAnother(state);
        await state.UsageForm.StartChangingLinkCommand.ExecuteAsync();
        shown.IsAnother(state).Should().BeFalse();

        state.UsageForm.PickLinkTarget(state.UsageForm.ChangeLinkOptions.Single(o => o.SubRecipe!.Name == "Lean Dough"));
        await Settle.UntilAsync(state, () => state.UsageForm.EditingUsage!.SubRecipeId != houseId, () => "still the old link");

        shown.IsAnother(state).Should().BeTrue();
    });

    // Cream Loaf, linking House Dough and Rich Filling, is open; Cream Roll links House Dough alone.
    private async Task<(ProductForm State, int HouseId, int FlourId)> OpenedAsync()
    {
        var doughId = await AddRoleAsync("Dough");
        var fillingId = await AddRoleAsync("Filling");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var subRecipes = new SubRecipeRepository(CreateDbContextFactory());
        var houseId = await subRecipes.SaveStandaloneAsync(new SubRecipe { Name = "House Dough", RoleId = doughId }, [(flourId, 1000m)], Cancellation);
        await subRecipes.SaveStandaloneAsync(new SubRecipe { Name = "Lean Dough", RoleId = doughId }, [(flourId, 900m)], Cancellation);
        var richId = await subRecipes.SaveStandaloneAsync(new SubRecipe { Name = "Rich Filling", RoleId = fillingId }, [(flourId, 500m)], Cancellation);
        var loafId = await AddProductAsync("Cream Loaf");
        LinkedUsageDraft Link(int id) => new(id, UsageAuthoredField.WeightPerPiece, 30m);
        await SaveRecipeAsync(loafId, new RecipeDraft([], [Link(houseId), Link(richId)]));
        await SaveRecipeAsync(await AddProductAsync("Cream Roll"), new RecipeDraft([], [Link(houseId)]));
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.Pick(state.Products.Single(p => p.Id == loafId));
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.Recipe.UsageEdits.Count == 2, () => $"usage rows={state.Recipe.UsageEdits.Count}");
        return (state, houseId, flourId);
    }

    private ProductForm CreateState()
    {
        var factory = CreateDbContextFactory();
        return ProductsViews.Create(factory, CreateUnitOfWork()).Form!;
    }
}
