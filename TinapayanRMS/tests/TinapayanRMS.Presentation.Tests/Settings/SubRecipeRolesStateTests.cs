using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.UseCases.SubRecipes;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Recipe Roles table: its Product-owned tick saved with the rest, asked about first when it moves sub-recipes
/// (saying how many), and never for the Packaging role; its Into other sections tick, kept while a product has a section
/// in the role on another's lines; and the roles' order, the rows' own, which Save writes.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class SubRecipeRolesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private SubRecipeRolesState CreateState(bool confirm, List<string>? asked = null)
    {
        var state = new SubRecipeRolesState(
            new SubRecipeRoleEditor(new SubRecipeRoleRepository(CreateDbContextFactory()), new SubRecipeRoleValidator(), CreateUnitOfWork()),
            new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked?.Add(context.Input);
            context.SetOutput(confirm);
        });
        return state;
    }

    private static SubRecipeRoleRow Row(SubRecipeRolesState state, int id) => state.Rows.Single(r => r.Id == id);

    private async Task<SubRecipeRole> RoleAsync(int id) =>
        (await new SubRecipeRoleRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Single(r => r.Id == id);

    [Test]
    public Task Ticking_Product_owned_asks_first_saying_how_many_move_and_then_saves_it() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling");
        var cheeseId = await AddIngredientAsync("Cheese");
        var (productId, fillingId) = await AddProductWithSubRecipeAsync("Cheese Roll", fillingRoleId, [(cheeseId, 100m)]);
        List<string> asked = [];
        var state = CreateState(confirm: true, asked);
        await state.LoadCommand.ExecuteAsync();
        Row(state, fillingRoleId).IsProductOwned.Should().BeFalse();
        Row(state, fillingRoleId).CanTick.Should().BeTrue();

        Row(state, fillingRoleId).IsProductOwned = true;
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        asked.Should().ContainSingle().Which.Should().StartWith("Make Filling product-owned? 1 sub-recipe on the Sub-Recipes screen used by just one product");
        (await RoleAsync(fillingRoleId)).IsProductOwned.Should().BeTrue();
        Row(state, fillingRoleId).IsProductOwned.Should().BeTrue("the table shows it");
        (await new SubRecipeRepository(CreateDbContextFactory()).GetByIdsAsync([fillingId], Cancellation)).Single().OwnerProductId.Should().Be(productId);
    });

    [Test]
    public Task Declining_the_question_saves_nothing() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", isProductOwned: true);
        var state = CreateState(confirm: false);
        await state.LoadCommand.ExecuteAsync();

        Row(state, fillingRoleId).IsProductOwned = false;
        Row(state, fillingRoleId).Name = "Stuffing";
        await state.SaveCommand.ExecuteAsync();

        var saved = await RoleAsync(fillingRoleId);
        (saved.Name, saved.IsProductOwned).Should().Be(("Filling", true));
        state.HasUnsavedChanges.Should().BeTrue();
    });

    [Test]
    public Task One_question_covers_every_role_turned_and_every_one_deleted() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 1);
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 2, isProductOwned: true);
        var glazeRoleId = await AddRoleAsync("Glaze", sortOrder: 3);
        List<string> asked = [];
        var state = CreateState(confirm: true, asked);
        await state.LoadCommand.ExecuteAsync();

        Row(state, fillingRoleId).IsProductOwned = true;
        Row(state, toppingRoleId).IsProductOwned = false;
        state.SelectedRow = Row(state, glazeRoleId);
        await state.RemoveCommand.ExecuteAsync();
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        asked.Should().ContainSingle().Which.Should().StartWith("Make Filling product-owned?")
            .And.Contain("Stop making Topping product-owned?")
            .And.EndWith("Delete the 'Glaze' role? This can't be undone.");
        (await new SubRecipeRoleRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Select(r => (r.Name, r.IsProductOwned))
            .Should().Equal(("Filling", true), ("Topping", false));
    });

    [Test]
    public Task A_rename_alone_isnt_asked_about() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", isProductOwned: true);
        List<string> asked = [];
        var state = CreateState(confirm: false, asked);
        await state.LoadCommand.ExecuteAsync();

        Row(state, fillingRoleId).Name = "Stuffing";
        await state.SaveCommand.ExecuteAsync();

        asked.Should().BeEmpty();
        var saved = await RoleAsync(fillingRoleId);
        (saved.Name, saved.IsProductOwned).Should().Be(("Stuffing", true));
    });

    [Test]
    public Task The_Packaging_role_cant_be_ticked_and_a_new_role_can() => UiThread.RunAsync(async () =>
    {
        var packagingRoleId = await AddRoleAsync("Packaging", isPackaging: true);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();
        Row(state, packagingRoleId).CanTick.Should().BeFalse();

        var glaze = state.NewRow();
        glaze.CanTick.Should().BeTrue();
        glaze.Name = "Glaze";
        glaze.IsProductOwned = true;
        state.Rows.Add(glaze);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Rows.Single(r => r.Name == "Glaze").IsProductOwned.Should().BeTrue();
    });

    [Test]
    public Task Can_go_into_another_section_is_shown_saved_and_kept_while_a_product_uses_it() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1, isProductOwned: true);
        var spongeRoleId = await AddRoleAsync("Sponge", sortOrder: 2, isProductOwned: true);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();
        Row(state, spongeRoleId).CanGoIntoOtherSections.Should().BeFalse();

        Row(state, spongeRoleId).CanGoIntoOtherSections = true;
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await RoleAsync(spongeRoleId)).CanGoIntoOtherSections.Should().BeTrue();
        Row(state, spongeRoleId).CanGoIntoOtherSections.Should().BeTrue("the table shows it");

        // A product puts the sponge on its dough's lines: now it stays ticked.
        var flourId = await AddIngredientAsync("Flour");
        var productId = await AddProductAsync("Spanish Bread");
        await SaveRecipeAsync(productId, new RecipeDraft(
            [
                new NewSubRecipeDraft(doughRoleId, [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m)
                {
                    SectionLines = [new SectionLineDraft(RecipeDraft.SectionIdOf(0, 1), 300m, null, 1)],
                },
                new NewSubRecipeDraft(spongeRoleId, [(flourId, 400m)], UsageAuthoredField.WeightPerPiece, 0m),
            ],
            []));
        Row(state, spongeRoleId).CanGoIntoOtherSections = false;
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().StartWith("Spanish Bread has a Sponge section on another section's lines.");
        (await RoleAsync(spongeRoleId)).CanGoIntoOtherSections.Should().BeTrue();
    });

    [Test]
    public Task The_rows_are_in_the_roles_order_and_a_new_role_goes_where_its_row_is() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Filling", sortOrder: 2);
        await AddRoleAsync("Dough", sortOrder: 1);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Select(r => r.Name).Should().Equal("Dough", "Filling");

        var glaze = state.NewRow();
        glaze.Name = "Glaze";
        state.Rows.Add(glaze);
        state.Rows.Move(2, 1);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Rows.Select(r => (r.Name, r.SortOrder)).Should().Equal(("Dough", 1), ("Glaze", 2), ("Filling", 3));
    });

    [Test]
    public Task A_row_dragged_to_another_place_is_a_change_Save_writes() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        await AddRoleAsync("Filling", sortOrder: 2);
        await AddRoleAsync("Topping", sortOrder: 3);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();
        state.HasUnsavedChanges.Should().BeFalse();

        state.Rows.Move(2, 0);
        state.HasUnsavedChanges.Should().BeTrue("the order is the roles' own");
        state.Rows.Move(0, 2);
        state.HasUnsavedChanges.Should().BeFalse("it's back as it was");

        state.Rows.Move(1, 0);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.HasUnsavedChanges.Should().BeFalse();
        (await new SubRecipeRoleRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Select(r => (r.Name, r.SortOrder))
            .Should().Equal(("Filling", 1), ("Dough", 2), ("Topping", 3));
    });

    [Test]
    public Task The_Packaging_role_cant_be_removed() => UiThread.RunAsync(async () =>
    {
        var packagingRoleId = await AddRoleAsync("Packaging", sortOrder: 1, isPackaging: true);
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 2);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();

        state.SelectedRow = Row(state, packagingRoleId);
        state.RemoveCommand.CanExecute().Should().BeFalse("its deletion would refuse the whole Save");
        state.SelectedRow = Row(state, doughRoleId);
        state.RemoveCommand.CanExecute().Should().BeTrue();
    });

    [Test]
    public Task A_load_with_an_unsaved_rename_takes_an_order_changed_elsewhere_and_Save_keeps_it() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 3);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();
        Row(state, fillingRoleId).Name = "Stuffing";

        // Another copy of the app puts Topping first.
        await new SubRecipeRoleRepository(CreateDbContextFactory()).ReorderAsync([toppingRoleId, doughRoleId, fillingRoleId], Cancellation);
        await state.LoadCommand.ExecuteAsync();

        state.Rows.Select(r => r.Name).Should().Equal("Topping", "Dough", "Stuffing");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await new SubRecipeRoleRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Select(r => r.Name)
            .Should().Equal("Topping", "Dough", "Stuffing");
    });

    [Test]
    public Task Deleting_a_role_numbers_the_rest_again() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        await AddRoleAsync("Topping", sortOrder: 3);
        var state = CreateState(confirm: true);
        await state.LoadCommand.ExecuteAsync();

        state.SelectedRow = Row(state, fillingRoleId);
        await state.RemoveCommand.ExecuteAsync();
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Rows.Select(r => (r.Name, r.SortOrder)).Should().Equal(("Dough", 1), ("Topping", 2));
    });

    [Test]
    public void The_question_says_what_turning_it_off_does()
    {
        SubRecipeRolesState.OwnershipChangeMessage(new SubRecipeRole { Name = "Topping", IsProductOwned = false }, 3)
            .Should().Be("Stop making Topping product-owned? The 3 sub-recipes products own in it will move to the Sub-Recipes screen, still used by the same products, which will link them. Add-ins merged into their lines stay merged.");
    }
}
