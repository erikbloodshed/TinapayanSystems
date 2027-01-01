using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Products;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Products;

/// <summary>
/// The Products view: TinapayanRMS's production-stage products in folders by category, each with the rule TinapayanBMS
/// keeps for it, edited in its tab with undo, and a Save refused over another PC's.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Only_production_products_are_listed_by_category_with_their_rules() => UiThread.RunAsync(async () =>
    {
        await AddProductsAsync();
        await RulesRepository().SaveAsync(new ProductRule { RmsProductId = 2, CachedName = "Cream Puff", IsHighRisk = true }, null, Cancellation);

        var view = await LoadedViewAsync();

        view.ErrorMessage.Should().BeNull();
        view.List.Rows.Select(r => r.Name).Should().Equal("Cream Puff", "Pandesal");
        view.List.Tree.Roots.Select(f => (f.Title, f.Count)).Should().Equal(("Breads", 1), ("Pastries", 1));
        view.List.Tree.Find(2)!.RuleText.Should().Be("High-risk");
        view.List.Tree.Find(1)!.RuleText.Should().BeEmpty();
    });

    [Test]
    public Task A_products_first_rule_is_saved_and_then_changed() => UiThread.RunAsync(async () =>
    {
        await AddProductsAsync();
        var view = await LoadedViewAsync();

        view.OpenRecord(2);
        var form = view.Form!;
        form.Caption.Should().StartWith("Pastries · No rule yet");
        form.IsHighRisk = true;
        form.MaxPerDay = 100m;
        form.StorageInstructions = "Keep chilled; eat within 24 hours";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("Cream Puff's rule was saved.");
        (form.HasUnsavedChanges, form.Caption).Should().Be((false, "Pastries"));

        form.MinimumNoticeHours = 48;
        await form.SaveCommand.ExecuteAsync();

        var saved = (await RulesRepository().GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        (saved.IsHighRisk, saved.MaxPerDay, saved.MinimumNoticeHours, saved.StorageInstructions).Should().Be((true, 100m, 48, "Keep chilled; eat within 24 hours"));
    });

    [Test]
    public Task An_edit_is_undone() => UiThread.RunAsync(async () =>
    {
        await AddProductsAsync();
        var view = await LoadedViewAsync();
        view.OpenRecord(1);
        var form = view.Form!;

        ((IUndoRecorder)form).AsUndoStep(() => form.DailyCapacity = 500m);
        form.HasUnsavedChanges.Should().BeTrue();
        await form.UndoCommand.ExecuteAsync();

        (form.DailyCapacity, form.HasUnsavedChanges).Should().Be((null, false));
    });

    [Test]
    public Task A_save_over_a_rule_saved_since_on_another_pc_is_refused_and_what_is_typed_stays() => UiThread.RunAsync(async () =>
    {
        await AddProductsAsync();
        var view = await LoadedViewAsync();
        view.OpenRecord(1);
        var form = view.Form!;
        await RulesRepository().SaveAsync(new ProductRule { RmsProductId = 1, CachedName = "Pandesal", MinimumNoticeHours = 12 }, null, Cancellation);

        ((IUndoRecorder)form).AsUndoStep(() => form.DailyCapacity = 500m);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Pandesal"));
        form.DailyCapacity.Should().Be(500m);
        (await RulesRepository().GetAllAsync(Cancellation)).Single().DailyCapacity.Should().BeNull();
    });

    [Test]
    public Task A_rule_that_isnt_allowed_is_refused_in_the_rules_words() => UiThread.RunAsync(async () =>
    {
        await AddProductsAsync();
        var view = await LoadedViewAsync();
        view.OpenRecord(1);
        var form = view.Form!;

        form.DailyCapacity = 0m;
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("What the business can make in a day must be more than 0, or leave it empty for no limit.");
    });

    [Test]
    public Task The_vim_keys_open_a_product_by_name() => UiThread.RunAsync(async () =>
    {
        await AddProductsAsync();
        var view = await LoadedViewAsync();

        view.OpenByName("cream").Should().BeTrue();

        view.Form!.TabTitle.Should().Be("Cream Puff");
    });

    private ProductRuleRepository RulesRepository() => new(CreateDbContextFactory());

    private async Task AddProductsAsync()
    {
        await using var dbContext = CreateDbContext();
        dbContext.RecipeProducts.AddRange(
            new RecipeProduct { Id = 1, Name = "Pandesal", Category = "Breads", Stage = "Production" },
            new RecipeProduct { Id = 2, Name = "Cream Puff", Category = "Pastries", Stage = "Production" },
            new RecipeProduct { Id = 3, Name = "Trial Bun", Category = "Breads", Stage = "ResearchAndDevelopment" });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<ProductsState> LoadedViewAsync()
    {
        var factory = CreateDbContextFactory();
        var view = new ProductsState(new RecipeCopyRepository(factory), new ProductRuleRepository(factory), new InMemoryViewStateStore(), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        return view;
    }
}
