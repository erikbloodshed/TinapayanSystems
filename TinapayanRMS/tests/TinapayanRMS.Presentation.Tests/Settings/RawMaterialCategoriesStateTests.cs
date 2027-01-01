using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.RawMaterials;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Material Categories table (what every table shares is ProductCategoriesStateTests'): a new row starts as an
/// ingredient category and is blank until named or retyped, a row's type is saved with it, and Save asks before deleting.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class RawMaterialCategoriesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private RawMaterialCategoryEditor CreateEditor() =>
        new(new RawMaterialCategoryRepository(CreateDbContextFactory()), new RawMaterialCategoryValidator(), CreateUnitOfWork());

    private RawMaterialCategoriesState CreateState(List<string>? asked = null)
    {
        var state = new RawMaterialCategoriesState(CreateEditor(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked?.Add(context.Input);
            context.SetOutput(true);
        });
        return state;
    }

    [Test]
    public void A_new_row_is_an_ingredient_one_and_blank_until_named_or_retyped()
    {
        var row = new RawMaterialCategoryRow();

        row.Type.Should().Be(RawMaterialCategoryType.Ingredient);
        row.IsBlank.Should().BeTrue();
        row.Type = RawMaterialCategoryType.Made;
        row.IsBlank.Should().BeFalse();
    }

    [Test]
    public Task A_rows_type_is_saved_with_it_and_Save_asks_before_deleting() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().AddAsync("Spare", RawMaterialCategoryType.Ingredient, Cancellation);
        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedRow = state.Rows.Single();
        await state.RemoveCommand.ExecuteAsync();
        var row = state.NewRow();
        row.Name = "Boxes";
        row.Type = RawMaterialCategoryType.Packaging;
        state.Rows.Add(row);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Material categories saved.");
        asked.Should().Equal("Delete the 'Spare' category? This cannot be undone.");
        state.Rows.Select(r => (r.Name, r.Type)).Should().Equal(("Boxes", RawMaterialCategoryType.Packaging));
    });
}
