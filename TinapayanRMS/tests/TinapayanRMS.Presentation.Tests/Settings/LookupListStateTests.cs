using AwesomeAssertions;
using Serilog;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.UseCases.RawMaterials;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// What Settings' list tabs share (LookupListState), through Material Categories: a pick loads the form, Save adds a new
/// item or changes the picked one and then clears the form, a load keeps the pick and the typing, and Delete asks first.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class LookupListStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private RawMaterialCategoriesState CreateState(bool confirm = true, List<string>? asked = null)
    {
        var state = new RawMaterialCategoriesState(
            new RawMaterialCategoryEditor(new RawMaterialCategoryRepository(CreateDbContextFactory()), new RawMaterialCategoryValidator()),
            new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked?.Add(context.Input);
            context.SetOutput(confirm);
        });
        return state;
    }

    private static async Task AddAsync(RawMaterialCategoriesState state, string name, RawMaterialCategoryType type)
    {
        await state.NewCommand.ExecuteAsync();
        state.EditingName = name;
        state.EditingType = type;
        await state.SaveCommand.ExecuteAsync();
    }

    [Test]
    public Task Save_adds_a_new_one_then_clears_the_form_for_the_next() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.FormTitle.Should().Be("New Category");

        await AddAsync(state, "Flour", RawMaterialCategoryType.Ingredient);
        await AddAsync(state, "Boxes", RawMaterialCategoryType.Packaging);

        state.ErrorMessage.Should().BeNull();
        state.Items.Select(c => (c.Name, c.Type)).Should().Equal(("Boxes", RawMaterialCategoryType.Packaging), ("Flour", RawMaterialCategoryType.Ingredient));
        state.SelectedItem.Should().BeNull();
        state.EditingName.Should().BeEmpty();
        state.EditingType.Should().Be(RawMaterialCategoryType.Ingredient);
        state.FormTitle.Should().Be("New Category");
    });

    [Test]
    public Task A_pick_loads_the_form_and_Save_changes_that_one() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        await AddAsync(state, "Flour", RawMaterialCategoryType.Ingredient);

        state.Pick(state.Items.Single());
        state.FormTitle.Should().Be("Edit Category");
        state.EditingName.Should().Be("Flour");
        state.EditingType.Should().Be(RawMaterialCategoryType.Ingredient);

        state.EditingName = "Flours";
        await state.SaveCommand.ExecuteAsync();

        state.Items.Should().ContainSingle().Which.Name.Should().Be("Flours");
        state.SelectedItem.Should().BeNull();
    });

    [Test]
    public Task A_load_keeps_the_pick_and_what_was_typed() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        await AddAsync(state, "Flour", RawMaterialCategoryType.Ingredient);
        state.Pick(state.Items.Single());
        state.EditingName = "Flours";

        await state.LoadCommand.ExecuteAsync();

        state.SelectedItem.Should().BeSameAs(state.Items.Single());
        state.EditingName.Should().Be("Flours");
    });

    [Test]
    public Task The_item_showing_picked_again_keeps_what_was_typed() => UiThread.RunAsync(async () =>
    {
        // As a grid telling of the row it already has picked does.
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        await AddAsync(state, "Flour", RawMaterialCategoryType.Ingredient);
        state.Pick(state.Items.Single());
        state.EditingName = "Flours";

        state.Pick(state.Items.Single());

        state.EditingName.Should().Be("Flours");
    });

    [Test]
    public Task A_form_the_validator_refuses_saves_nothing_and_says_why() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().NotBeNullOrEmpty();
        state.Items.Should().BeEmpty();
    });

    [Test]
    public Task Delete_asks_first_and_does_nothing_when_declined() => UiThread.RunAsync(async () =>
    {
        List<string> asked = [];
        var state = CreateState(confirm: false, asked);
        await state.LoadCommand.ExecuteAsync();
        await AddAsync(state, "Flour", RawMaterialCategoryType.Ingredient);
        state.DeleteCommand.CanExecute().Should().BeFalse("nothing's picked");
        state.Pick(state.Items.Single());

        await state.DeleteCommand.ExecuteAsync();

        asked.Should().Equal("Delete the 'Flour' category? This can't be undone.");
        state.Items.Should().ContainSingle();
    });

    [Test]
    public Task Delete_confirmed_removes_it_and_clears_the_form() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        await AddAsync(state, "Flour", RawMaterialCategoryType.Ingredient);
        state.Pick(state.Items.Single());

        await state.DeleteCommand.ExecuteAsync();

        state.Items.Should().BeEmpty();
        state.SelectedItem.Should().BeNull();
        state.EditingName.Should().BeEmpty();
    });
}
