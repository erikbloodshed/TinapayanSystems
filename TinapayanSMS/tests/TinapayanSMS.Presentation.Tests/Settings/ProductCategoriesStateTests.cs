using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.Settings;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Product Categories page: the categories the products are in, each a row whose code format is typed and saved with the
/// rest at once; a format that isn't one run of # refused with why; a category removed asked about first.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductCategoriesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_code_format_typed_and_a_category_added_are_saved_at_once() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var state = await OpenAsync();

        var listed = state.Rows.Select(r => r.Name).ToList();
        state.Rows.Single(r => r.Name == "Breads").CodeFormat = "BRD-####";
        var cakes = state.NewRow();
        (cakes.Name, cakes.CodeFormat) = ("Cakes", "CAK-###");
        state.Rows.Add(cakes);
        await state.SaveCommand.ExecuteAsync();

        listed.Should().Equal("Breads", "Pastries");
        (state.ErrorMessage, state.HasUnsavedChanges).Should().Be(((string?)null, false));
        state.Rows.Select(r => (r.Name, r.CodeFormat)).Should().Equal(("Breads", "BRD-####"), ("Cakes", "CAK-###"), ("Pastries", ""));
    });

    [Test]
    public Task A_code_format_without_one_run_of_hashes_is_refused() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var state = await OpenAsync();

        state.Rows.Single(r => r.Name == "Breads").CodeFormat = "BRD-##-##";
        await state.SaveCommand.ExecuteAsync();

        (state.ErrorMessage, state.HasUnsavedChanges).Should().Be(("A code format has one run of # where the number goes, such as BRD-####.", true));
    });

    [Test]
    public Task A_category_removed_is_deleted_once_confirmed_and_its_products_left_uncategorized() => UiThread.RunAsync(async () =>
    {
        var (_, ensaymada, _, _) = await AddBusinessAsync();
        var state = await OpenAsync();
        string? asked = null;
        using var yes = state.ConfirmDelete.RegisterHandler(ask =>
        {
            asked = ask.Input;
            ask.SetOutput(true);
        });

        state.SelectedRow = state.Rows.Single(r => r.Name == "Pastries");
        await state.RemoveCommand.ExecuteAsync();
        await state.SaveCommand.ExecuteAsync();

        asked.Should().Be("Delete the 'Pastries' category? Its products become Uncategorized. This cannot be undone.");
        state.Rows.Select(r => r.Name).Should().Equal("Breads");
        await using var dbContext = CreateDbContext();
        (await dbContext.Products.SingleAsync(p => p.Id == ensaymada.Id, Cancellation)).Category.Should().BeNull();
    });

    private async Task<ProductCategoriesState> OpenAsync()
    {
        var state = new ProductCategoriesState(new ProductCategoryRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
