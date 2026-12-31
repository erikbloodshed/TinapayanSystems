using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Presentation.App;
using TinapayanRMS.UseCases.QuickFind;

namespace TinapayanRMS.Presentation.Tests.App;

/// <summary>Find (Ctrl+K): every raw material, standalone sub-recipe and product by name, best first.</summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class QuickFindStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Every_screens_records_are_found_by_name_and_say_what_they_are() => UiThread.RunAsync(async () =>
    {
        var ubeId = await AddIngredientAsync("Ube Halaya");
        var fillingId = await AddRecipeAsync("Ube Filling", [(ubeId, 500m)]);
        var pandesalId = await AddProductAsync("Ube Cheese Pandesal");
        await AddProductAsync("Cheese Roll");
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.Query = "ube";

        find.Results.Select(r => (r.Address, r.Name, r.Kind)).Should().Equal(
            ($"products/{pandesalId}", "Ube Cheese Pandesal", "Product"),
            ($"sub-recipes/{fillingId}", "Ube Filling", "Sub-Recipe"),
            ($"raw-materials/{ubeId}", "Ube Halaya", "Raw Material"));
        find.Results[1].Group.Should().Be("Base", "a sub-recipe's role");
        find.SelectedResult.Should().Be(find.Results[0]);
        find.ResultsNote.Should().BeNull();
    });

    [Test]
    public Task A_deleted_product_isnt_found() => UiThread.RunAsync(async () =>
    {
        await AddProductAsync("Pandesal");
        var gone = await AddProductAsync("Pandesal Old");
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(gone, Cancellation);
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.Query = "pandesal";

        find.Results.Select(r => r.Name).Should().Equal("Pandesal");
    });

    [Test]
    public void Every_word_is_matched_ignoring_case_and_accents_with_the_closest_names_first()
    {
        QuickFindResult[] records =
        [
            new("products/1", "Cheese Ensaymada", "Product", null),
            new("products/2", "Ensaymada", "Product", null),
            new("products/3", "Ensaymada Ube", "Product", null),
            new("products/4", "Mini-Ensaymada", "Product", null),
            new("products/5", "Pansensaymada", "Product", null),
            new("raw-materials/6", "Crème Fraîche", "Raw Material", "Dairy"),
        ];

        QuickFindState.Match(records, " ensaymada ").Select(r => r.Address[^1]).Should().Equal(['2', '3', '1', '4', '5'], "exact, starts with, a word starts with, then holds it");
        QuickFindState.Match(records, "ube ENSAY").Select(r => r.Address).Should().Equal("products/3");
        QuickFindState.Match(records, "creme fraiche").Select(r => r.Address).Should().Equal("raw-materials/6");
        QuickFindState.Match(records, "   ").Should().BeEmpty();
    }

    [Test]
    public Task A_screen_is_found_by_the_Menus_name_and_its_tabs_beside_the_records() => UiThread.RunAsync(async () =>
    {
        await AddProductAsync("Product Sampler");
        var find = Create();
        find.Screens = [new("products", "Product List", "Screen", "Recipes") { OtherName = "Products" }];
        await find.LoadCommand.ExecuteAsync();

        find.Query = "products";
        find.Results.Select(r => r.Address).Should().Equal("products");

        find.Query = "product";
        find.Results.Select(r => r.Name).Should().Equal("Product List", "Product Sampler");
    });

    [Test]
    public Task Nothing_found_says_so_and_nothing_typed_says_nothing() => UiThread.RunAsync(async () =>
    {
        await AddProductAsync("Pandesal");
        var find = Create();
        await find.LoadCommand.ExecuteAsync();

        find.ResultsNote.Should().BeNull();
        find.Query = "zzz";

        find.Results.Should().BeEmpty();
        find.SelectedResult.Should().BeNull();
        find.ResultsNote.Should().Contain("\"zzz\"");
    });

    private QuickFindState Create()
    {
        var factory = CreateDbContextFactory();
        return new QuickFindState(
            new QuickFindQueries(new RawMaterialRepository(factory), new SubRecipeRepository(factory), new ProductRepository(factory)),
            new LoggerConfiguration().CreateLogger());
    }
}
