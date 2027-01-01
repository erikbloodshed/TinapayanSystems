using System.Globalization;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.Presentation.SubRecipes;

namespace TinapayanRMS.Presentation.Tests.SubRecipes;

/// <summary>
/// The Sub-Recipes list's right-click menus, its keys and its selection, as RawMaterialsStateTreeTests has them for
/// the Raw Materials list: what each menu offers a sub-recipe, several sub-recipes, a role's folder and the list
/// itself, and what each item does, run as the menu runs it. A recipe only moves between recipe roles, and a packaging set
/// stays in the Packaging role.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public class SubRecipesStateTreeTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_sub_recipes_menu_moves_it_to_another_recipe_role_and_offers_rename_and_delete() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        await AddRoleAsync("Filling", sortOrder: 2);
        await AddRoleAsync("Packaging", sortOrder: 3, isPackaging: true);
        var doughId = await AddRecipeAsync("Pandesal Dough", doughRoleId);
        var state = await LoadedStateAsync();
        var leaf = state.View.List.SubRecipeTree.Find(doughId)!;
        state.View.List.SelectedTreeNode = leaf;

        var menu = state.View.List.TreeMenuFor(leaf);

        Headers(menu).Should().Equal("Move to", "Rename", "Make In-House Ingredient…", "Delete");
        menu.Single(i => i.Header == "Rename").Gesture.Should().Be("F2");
        menu.Single(i => i.Header == "Delete").Gesture.Should().Be("Del");
        var moveTo = menu.Single(i => i.Header == "Move to").Items;
        moveTo.Select(i => i.Header).Should().Equal(["Dough", "Filling"], "only the recipe roles, in their order");
        moveTo.Single(i => i.Header == "Dough").IsEnabled.Should().BeFalse("it is in that folder already");
    });

    [Test]
    public Task A_packaging_set_has_nowhere_to_move_and_nor_has_one_picked_with_a_recipe() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var packagingRoleId = await AddRoleAsync("Packaging", sortOrder: 2, isPackaging: true);
        var doughId = await AddRecipeAsync("Pandesal Dough", doughRoleId);
        var setId = await AddPackagingSetAsync("Gift Set", packagingRoleId);
        var state = await LoadedStateAsync();
        var set = state.View.List.SubRecipeTree.Find(setId)!;

        Headers(state.View.List.TreeMenuFor(set)).Should().Equal("Rename", "Delete");

        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Find(doughId);
        state.View.List.SelectedTreeNodes.Add(set);

        state.View.List.TreeMenuFor(set).Should().BeEmpty();
    });

    [Test]
    public Task A_drop_moves_recipes_onto_another_roles_folder_and_gives_the_first_back_to_bring_into_view() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        var state = await LoadedStateAsync();
        IListTreeScreen screen = state.View.List;
        var halaya = state.View.List.SubRecipeTree.Find(halayaId)!;
        var filling = state.View.List.SubRecipeTree.Folder(fillingRoleId)!;

        screen.CanDrag(halaya).Should().BeTrue();
        screen.CanDrag(filling).Should().BeFalse("a folder is not dragged");
        screen.CanDrop([halaya], state.View.List.SubRecipeTree.Folder(doughRoleId)).Should().BeFalse("it is there already");

        (await screen.DropAsync([halaya], filling)).Should().BeSameAs(halaya);

        (await RoleOfAsync(halayaId)).Should().Be(fillingRoleId);
        filling.SubRecipes.Should().ContainSingle();
        state.View.List.MoveNotice.Should().Be("Moved Ube Halaya to Filling");
    });

    [Test]
    public Task A_drop_made_while_a_move_is_still_saving_does_nothing() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        var yemaId = await AddRecipeAsync("Yema", doughRoleId);
        var state = await LoadedStateAsync();
        IListTreeScreen screen = state.View.List;

        var firstMove = state.View.List.MoveSubRecipesCommand.ExecuteAsync([new SubRecipeMove(halayaId, fillingRoleId)]);
        state.View.List.MoveSubRecipesCommand.CanExecute([]).Should().BeFalse("the move is under way, as a drop would find it");
        (await screen.DropAsync([state.View.List.SubRecipeTree.Find(yemaId)!], state.View.List.SubRecipeTree.Folder(fillingRoleId)))
            .Should().BeNull("a move is still saving");
        await firstMove;

        (await RoleOfAsync(halayaId)).Should().Be(fillingRoleId);
        (await RoleOfAsync(yemaId)).Should().Be(doughRoleId, "the drop made meanwhile did nothing");
    });

    [Test]
    public Task Move_to_saves_at_once_says_so_and_Undo_on_the_notice_puts_it_back() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        var state = await LoadedStateAsync();

        await RunAsync(MoveToItem(state, halayaId, "Filling"));

        state.ErrorMessage.Should().BeNull();
        (await RoleOfAsync(halayaId)).Should().Be(fillingRoleId);
        state.View.List.SubRecipeTree.Folder(fillingRoleId)!.SubRecipes.Should().ContainSingle();
        state.View.List.MoveNotice.Should().Be("Moved Ube Halaya to Filling");

        await state.View.List.UndoMoveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await RoleOfAsync(halayaId)).Should().Be(doughRoleId);
        state.View.List.SubRecipeTree.Folder(doughRoleId)!.SubRecipes.Should().ContainSingle();
        state.View.List.MoveNotice.Should().BeNull("an undone move leaves nothing to undo");
        state.View.List.UndoMoveCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task Several_picked_move_together_and_the_one_showing_stays_on_the_form() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        var jamId = await AddRecipeAsync("Ube Jam", doughRoleId);
        var custardId = await AddRecipeAsync("Custard", fillingRoleId);
        var state = await OpenedStateAsync(halayaId);
        var tree = state.View.List.SubRecipeTree;

        // Ctrl+clicks: the rows join the first, which stays the one showing.
        state.View.List.SelectedTreeNodes.Add(tree.Find(jamId)!);
        state.View.List.SelectedTreeNodes.Add(tree.Find(custardId)!);
        state.SelectedRow!.Id.Should().Be(halayaId);

        var menu = state.View.List.TreeMenuFor(tree.Find(jamId));

        Headers(menu).Should().Equal(["Move 3 Sub-Recipes to"], "renaming or deleting is for one at a time");
        await RunAsync(menu[0].Items.Single(i => i.Header == "Filling"));

        state.ErrorMessage.Should().BeNull();
        (await RoleOfAsync(halayaId)).Should().Be(fillingRoleId);
        (await RoleOfAsync(jamId)).Should().Be(fillingRoleId);
        state.View.List.MoveNotice.Should().Be("Moved 2 sub-recipes to Filling", "Custard was there already");
        state.View.List.SelectedTreeSubRecipes.Select(l => l.Row.Id).Should().Equal(halayaId, jamId, custardId);
        state.SelectedRow!.Id.Should().Be(halayaId);
    });

    [Test]
    public Task A_move_of_the_one_showing_moves_its_Role_picker_and_leaves_what_else_is_typed_to_save() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        var state = await OpenedStateAsync(halayaId);
        Edit(state, () => state.Batch.Lines[0].Grams = 250m);

        await RunAsync(MoveToItem(state, halayaId, "Filling"));

        state.ErrorMessage.Should().BeNull();
        state.EditingRole!.Id.Should().Be(fillingRoleId);
        state.Batch.Lines[0].Grams.Should().Be(250m);
        state.History.IsDirty.Should().BeTrue("the grams are still to be saved");

        state.TryUndo().Should().BeTrue();

        state.Batch.Lines[0].Grams.Should().Be(100m);
        state.EditingRole!.Id.Should().Be(fillingRoleId, "no undo takes back a move that is saved");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task A_refused_move_says_why_and_moves_nothing() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 3);
        var glazeId = await AddRecipeAsync("Glaze", fillingRoleId);
        var ownGlazeId = await AddRecipeAsync("Cream Loaf Topping: Glaze", doughRoleId);
        var productId = await AddProductAsync("Cream Loaf");
        await SaveRecipeAsync(productId, new RecipeDraft(
            [],
            [
                new LinkedUsageDraft(glazeId, UsageAuthoredField.WeightPerPiece, 5m),
                new LinkedUsageDraft(ownGlazeId, UsageAuthoredField.WeightPerPiece, 5m),
            ]));
        var state = await LoadedStateAsync();
        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Find(glazeId);
        state.View.List.SelectedTreeNodes.Add(state.View.List.SubRecipeTree.Find(ownGlazeId)!);

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(glazeId)).Single().Items.Single(i => i.Header == "Topping"));

        state.ErrorMessage.Should().StartWith("Cream Loaf, which links this sub-recipe, has two Topping sub-recipes called Glaze.");
        state.View.List.MoveNotice.Should().BeNull();
        state.View.List.SubRecipeTree.Folder(toppingRoleId)!.SubRecipes.Should().BeEmpty();
        (await RoleOfAsync(glazeId)).Should().Be(fillingRoleId);
    });

    [Test]
    public Task Rename_types_the_name_in_place_saves_it_and_leaves_what_else_is_typed_to_save() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        var state = await OpenedStateAsync(halayaId);
        Edit(state, () => state.Batch.Lines[0].Grams = 250m);
        var halaya = state.View.List.SubRecipeTree.Find(halayaId)!;

        await RunAsync(state.View.List.TreeMenuFor(halaya).Single(i => i.Header == "Rename"));

        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(halaya, "Ube Halaya"));

        await state.View.List.CommitTreeNameAsync(" Ube Spread ");
        await state.View.List.CommitTreeNameAsync("Ube Spread Again");

        state.ErrorMessage.Should().BeNull();
        state.View.List.TreeNameEdit.Should().BeNull();
        await using (var dbContext = CreateDbContext())
        {
            var saved = await dbContext.SubRecipes.SingleAsync(s => s.Id == halayaId, Cancellation);
            saved.Name.Should().Be("Ube Spread", "leaving the box after Enter saves nothing more");
            (await SubRecipeTotalsAsync(halayaId)).TotalWeight.Should().Be(100m, "the rename saves the name alone");
        }

        state.EditingName.Should().Be("Ube Spread");
        state.HeaderTitle.Should().Be("Ube Spread");
        state.View.List.SubRecipeTree.Find(halayaId)!.Title.Should().Be("Ube Spread");
        state.History.IsDirty.Should().BeTrue("the grams are still to be saved");

        state.TryUndo().Should().BeTrue();

        state.EditingName.Should().Be("Ube Spread", "no undo takes back a rename that is saved");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task A_rename_to_a_name_in_use_is_refused_says_why_and_brings_the_box_back() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var halayaId = await AddRecipeAsync("Ube Halaya", doughRoleId);
        await AddRecipeAsync("Ube Jam", doughRoleId);
        var state = await LoadedStateAsync();
        var halaya = state.View.List.SubRecipeTree.Find(halayaId)!;

        await RunAsync(state.View.List.TreeMenuFor(halaya).Single(i => i.Header == "Rename"));
        await state.View.List.CommitTreeNameAsync("ube jam");

        state.ErrorMessage.Should().NotBeNullOrEmpty();
        state.View.List.SubRecipeTree.Find(halayaId)!.Title.Should().Be("Ube Halaya");
        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(halaya, "ube jam"));

        // Esc, an empty name and the same name leave it be; so does a search.
        state.View.List.CancelTreeName();
        state.View.List.SelectedTreeNode = halaya;
        await RunAsync(state.View.List.TreeShortcut("F2")!);
        await state.View.List.CommitTreeNameAsync(" ");
        await RunAsync(state.View.List.TreeShortcut("F2")!);
        await state.View.List.CommitTreeNameAsync("Ube Halaya");
        await RunAsync(state.View.List.TreeShortcut("F2")!);
        state.View.List.SearchText = "ube";
        state.View.List.TreeNameEdit.Should().BeNull();
        (await NameOfAsync(halayaId)).Should().Be("Ube Halaya");
    });

    [Test]
    public Task New_names_the_sub_recipe_in_its_roles_folder_and_the_row_stays_until_Save_files_it() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var packagingRoleId = await AddRoleAsync("Packaging", sortOrder: 3, isPackaging: true);
        var ubeId = await AddIngredientAsync("Ube");
        var state = await LoadedStateAsync();
        var filling = state.View.List.SubRecipeTree.Folder(fillingRoleId)!;
        state.View.List.SearchText = "nothing like it";

        await RunAsync(state.View.List.TreeMenuFor(filling).Single(i => i.Header == "New Sub-Recipe Here"));

        state.View.List.SearchText.Should().BeEmpty("the search is cleared, so the new row shows");
        var row = state.View.List.SubRecipeTree.PendingSubRecipe!;
        filling.Children.Should().Equal(row);
        filling.Count.Should().Be(0, "it is not a sub-recipe until it is saved");
        state.View.List.SelectedTreeNode.Should().BeSameAs(row);
        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(row, "New sub-recipe"));
        state.View.List.TreeMenuFor(row).Should().BeEmpty();
        state.View.List.SelectedTreeSubRecipes.Should().BeEmpty();
        state.EditingRole!.Id.Should().Be(fillingRoleId);

        await state.View.List.CommitTreeNameAsync("Ube Halaya");

        state.ErrorMessage.Should().BeNull();
        state.View.List.TreeNameEdit.Should().BeNull();
        row.Title.Should().Be("Ube Halaya");
        state.EditingName.Should().Be("Ube Halaya");
        state.History.IsDirty.Should().BeTrue("Save is offered for it");

        await state.LoadCommand.ExecuteAsync();
        filling.Children.Should().Equal([row], "a load keeps it");

        Edit(state, () => state.Batch.Lines.Add(new IngredientLineRow(state.Ingredients.Single(i => i.Id == ubeId), 100m)));
        var version = state.FormVersion;
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.FormVersion.Should().Be(version, "its boxes and tables keep their place as it is saved");
        state.View.List.SubRecipeTree.PendingSubRecipe.Should().BeNull();
        filling.SubRecipes.Select(l => l.Title).Should().Equal("Ube Halaya");
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.SubRecipeTree.Find(state.SelectedRow!.Id));

        // In the Packaging role, a packaging set; Esc takes its row away, and Copy the form's.
        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Folder(packagingRoleId)).Single(i => i.Header == "New Packaging Set Here"));
        state.View.List.TreeNameEdit!.InitialText.Should().Be("New packaging set");
        state.View.List.CancelTreeName();
        state.View.List.SubRecipeTree.Folder(packagingRoleId)!.Children.Should().BeEmpty();
        state.View.List.SelectedTreeNode.Should().BeNull();
    });

    [Test]
    public Task The_toolbars_New_starts_a_sub_recipe_in_the_role_of_the_row_picked_in_the_list() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var packagingRoleId = await AddRoleAsync("Packaging", sortOrder: 3, isPackaging: true);
        var halayaId = await AddRecipeAsync("Ube Halaya", fillingRoleId);
        var boxSetId = await AddPackagingSetAsync("Box Set", packagingRoleId);
        var state = await OpenedStateAsync(halayaId);
        var list = state.View.List;

        async Task<(int? RoleId, string? Name)> NewFromToolbarAsync()
        {
            await list.NewSubRecipeInCommand.ExecuteAsync(null);
            var name = list.TreeNameEdit?.InitialText;
            list.CancelTreeName();
            return (state.View.Form!.EditingRole?.Id, name);
        }

        // The sub-recipe showing is the row picked: the new one goes in its role.
        list.SelectedTreeNode.Should().BeSameAs(list.SubRecipeTree.Find(halayaId));
        (await NewFromToolbarAsync()).Should().Be(((int?)fillingRoleId, "New sub-recipe"));

        // A role's folder picked: that role. The Packaging role, or a packaging set, starts a packaging set.
        list.SelectedTreeNode = list.SubRecipeTree.Folder(doughRoleId);
        (await NewFromToolbarAsync()).Should().Be(((int?)doughRoleId, "New sub-recipe"));
        list.SelectedTreeNode = list.SubRecipeTree.Find(boxSetId);
        (await NewFromToolbarAsync()).Should().Be(((int?)packagingRoleId, "New packaging set"));
        list.SelectedTreeNode = list.SubRecipeTree.Folder(packagingRoleId);
        (await NewFromToolbarAsync()).Should().Be(((int?)packagingRoleId, "New packaging set"));

        // Nothing picked: the first role, as New starts one.
        list.SelectedTreeNode = null;
        (await NewFromToolbarAsync()).Should().Be(((int?)doughRoleId, "New sub-recipe"));
    });

    [Test]
    public Task The_views_New_names_the_sub_recipe_in_the_first_role_and_Dont_Save_takes_the_row_away() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        await AddRoleAsync("Filling", sortOrder: 2);
        var state = await LoadedStateAsync();
        AnswerUnsavedChanges(state, UnsavedChangesAnswer.DontSave);
        var dough = state.View.List.SubRecipeTree.Folder(doughRoleId)!;

        await state.NewCommand.ExecuteAsync();
        await state.View.List.CommitTreeNameAsync("Sweet Dough");

        dough.Children.Select(c => c.Title).Should().Equal("Sweet Dough");

        (await state.ResolveUnsavedChangesAsync(revert: true)).Should().BeTrue("Do not Save puts the form back blank");

        state.View.List.SubRecipeTree.PendingSubRecipe.Should().BeNull("put back blank, it has no row");
        dough.Children.Should().BeEmpty();
        state.View.List.Rows.Should().BeEmpty();
    });

    [Test]
    public Task New_Here_starts_a_sub_recipe_in_the_folders_role_that_Save_files_there() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var packagingRoleId = await AddRoleAsync("Packaging", sortOrder: 3, isPackaging: true);
        var ubeId = await AddIngredientAsync("Ube");
        var state = await LoadedStateAsync();

        Headers(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Folder(packagingRoleId))).Should().StartWith(["New Packaging Set Here"]);

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Folder(fillingRoleId)).Single(i => i.Header == "New Sub-Recipe Here"));

        state.SelectedRow.Should().BeNull();
        state.EditingRole!.Id.Should().Be(fillingRoleId);
        state.History.IsDirty.Should().BeFalse("nothing is typed yet");

        Edit(state, () => state.EditingName = "Ube Halaya");
        Edit(state, () => state.Batch.Lines.Add(new IngredientLineRow(state.Ingredients.Single(i => i.Id == ubeId), 100m)));
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.View.List.SubRecipeTree.Folder(fillingRoleId)!.SubRecipes.Select(l => l.Title).Should().Equal("Ube Halaya");
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.SubRecipeTree.Find(state.SelectedRow!.Id));
    });

    [Test]
    public Task The_folder_and_list_menus_add_sub_recipes_and_roles_and_open_or_close_every_folder() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var packagingRoleId = await AddRoleAsync("Packaging", sortOrder: 2, isPackaging: true);
        var state = await LoadedStateAsync();
        var dough = state.View.List.SubRecipeTree.Folder(doughRoleId)!;

        Headers(state.View.List.TreeMenuFor(dough))
            .Should().Equal("New Sub-Recipe Here", "New Folder", "Rename Role", "Delete Role", "Expand All", "Collapse All");
        Headers(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Folder(packagingRoleId)))
            .Should().Equal(["New Packaging Set Here", "New Folder", "Rename Role", "Expand All", "Collapse All"], "the Packaging role is never deleted");
        var listMenu = state.View.List.TreeMenuFor(null);
        Headers(listMenu).Should().Equal("New Sub-Recipe", "New Folder", "Expand All", "Collapse All");

        await RunAsync(listMenu.Single(i => i.Header == "Collapse All"));
        state.View.List.SubRecipeTree.Roots.Should().OnlyContain(f => !f.IsExpanded);

        await RunAsync(state.View.List.TreeMenuFor(dough).Single(i => i.Header == "Expand All"));
        state.View.List.SubRecipeTree.Roots.Should().OnlyContain(f => f.IsExpanded);
    });

    [Test]
    public Task New_Folder_names_a_role_in_place_after_the_others_and_picks_it() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var state = await LoadedStateAsync();

        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));

        var folder = state.View.List.SubRecipeTree.PendingFolder!;
        state.View.List.SubRecipeTree.Roots.Select(f => f.Title).Should().Equal("Dough", "New folder");
        state.View.List.SelectedTreeNode.Should().BeSameAs(folder);
        state.View.List.TreeNameEdit!.Node.Should().BeSameAs(folder);
        state.View.List.TreeNameEdit.Hint.Should().Contain("Settings → Recipe Roles");
        state.View.List.TreeMenuFor(folder).Should().BeEmpty();

        await state.LoadCommand.ExecuteAsync();
        state.View.List.SubRecipeTree.Roots.Select(f => f.Title).Should().Equal(["Dough", "New folder"], "a load keeps it");

        await state.View.List.CommitTreeNameAsync("Glaze");

        state.ErrorMessage.Should().BeNull();
        state.View.List.SubRecipeTree.PendingFolder.Should().BeNull();
        state.Roles.Select(r => r.Name).Should().Equal("Dough", "Glaze");
        state.View.List.SubRecipeTree.Roots.Select(f => f.Title).Should().Equal("Dough", "Glaze");
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.SubRecipeTree.Roots[1]);

        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        await state.View.List.CommitTreeNameAsync("dough");

        state.Roles.Should().HaveCount(2, "a name that is a role already adds none");
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.SubRecipeTree.Roots[0]);

        // Esc and an empty name add nothing.
        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        state.View.List.CancelTreeName();
        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        await state.View.List.CommitTreeNameAsync(string.Empty);
        state.View.List.SubRecipeTree.Roots.Select(f => f.Title).Should().Equal("Dough", "Glaze");
        state.Roles.Should().HaveCount(2);
    });

    [Test]
    public Task Rename_Role_types_the_name_in_place_keeps_it_product_owned_and_the_picker_follows() => UiThread.RunAsync(async () =>
    {
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 1, isProductOwned: true);
        var glazeId = await AddRecipeAsync("Glaze", toppingRoleId);
        var state = await OpenedStateAsync(glazeId);
        var topping = state.View.List.SubRecipeTree.Folder(toppingRoleId)!;

        await RunAsync(state.View.List.TreeMenuFor(topping).Single(i => i.Header == "Rename Role"));

        state.View.List.TreeNameEdit!.Node.Should().BeSameAs(topping);
        state.View.List.TreeNameEdit.InitialText.Should().Be("Topping");
        await state.View.List.CommitTreeNameAsync("Toppings");

        state.ErrorMessage.Should().BeNull();
        await using (var dbContext = CreateDbContext())
        {
            var role = await dbContext.SubRecipeRoles.SingleAsync(Cancellation);
            (role.Name, role.IsProductOwned).Should().Be(("Toppings", true));
        }

        state.View.List.SubRecipeTree.Folder(toppingRoleId)!.Title.Should().Be("Toppings");
        state.EditingRole!.Name.Should().Be("Toppings");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task Delete_Role_is_greyed_while_a_sub_recipe_is_in_it_and_deletes_an_empty_one_once_asked() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var glazeRoleId = await AddRoleAsync("Glaze", sortOrder: 2);
        await AddRecipeAsync("Pandesal Dough", doughRoleId);
        await AddRecipeAsync("Ensaymada Dough", doughRoleId);
        var state = await LoadedStateAsync();
        string? question = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            question = interaction.Input;
            interaction.SetOutput(true);
        });

        // With a search on, the folder shows only one of them, but both keep the role.
        state.View.List.SearchText = "Pandesal";
        var doughMenu = state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Folder(doughRoleId));
        doughMenu.Single(i => i.Header.StartsWith("Delete Role", StringComparison.Ordinal)).Should()
            .Match<TreeMenuItem>(i => i.Header == "Delete Role (holds 2)" && !i.IsEnabled);
        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Folder(doughRoleId);
        state.View.List.TreeShortcut("Del").Should().BeNull("Del does nothing where the menu's item is greyed");
        state.View.List.SearchText = string.Empty;

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Folder(glazeRoleId)).Single(i => i.Header == "Delete Role"));

        state.ErrorMessage.Should().BeNull();
        question.Should().Be("Delete the 'Glaze' role? It holds no sub-recipes here. This cannot be undone.");
        state.Roles.Select(r => r.Name).Should().Equal("Dough");
        state.View.List.SubRecipeTree.Roots.Select(f => f.Title).Should().Equal("Dough");
    });

    [Test]
    public Task Delete_on_a_sub_recipe_asks_first_and_closes_its_tab_only_if_one_holds_it() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var pandesalId = await AddRecipeAsync("Pandesal Dough", doughRoleId);
        var ensaymadaId = await AddRecipeAsync("Ensaymada Dough", doughRoleId);
        var state = await OpenedStateAsync(pandesalId);
        string? question = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            question = interaction.Input;
            interaction.SetOutput(true);
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(ensaymadaId)).Single(i => i.Header == "Delete"));

        question.Should().Be("Delete 'Ensaymada Dough'? This cannot be undone.");
        state.View.List.Rows.Select(r => r.Name).Should().Equal("Pandesal Dough");
        state.SelectedRow!.Id.Should().Be(pandesalId, "the one showing was not the one deleted");

        state.View.Tabs.All.Should().ContainSingle("no tab held the one deleted");

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(pandesalId)).Single(i => i.Header == "Delete"));

        state.View.List.Rows.Should().BeEmpty();
        state.View.IsBlank(state.View.Tabs.Active!).Should().BeTrue("the tab holding the one deleted closed, and a new one shows");
        state.View.Form!.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task Make_In_House_Ingredient_makes_one_from_the_recipe_which_stays_on_the_list_and_lists_it_under_Used_By() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 1);
        var custardId = await AddRecipeAsync("Custard", fillingRoleId);
        var inHouseId = await MadeCategoryIdAsync();
        var state = await OpenedStateAsync(custardId);
        ChoicePromptRequest? asked = null;
        state.View.List.PromptForMadeIngredient.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(new ChoicePromptResult("Custard Filling", interaction.Input.InitialChoice, 5m));
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(custardId)).Single(i => i.Header == "Make In-House Ingredient…"));

        state.ErrorMessage.Should().BeNull();
        asked!.Title.Should().Be("Make In-House Ingredient");
        asked.InitialValue.Should().Be("Custard", "the name starts as the sub-recipe's");
        asked.Choices[asked.InitialChoice].Should().Be("In-House");
        asked.Number.Should().Be(new ChoicePromptNumber("Weight Loss %", 3m, 0m, 99.99m), "it starts where a new made ingredient on Raw Materials does");
        asked.Message.Should().Contain("Made from Custard, which stays in Sub-Recipes");
        state.View.List.Rows.Should().ContainSingle(r => r.Id == custardId, "the recipe stays where it is written");
        state.SuccessMessage.Should().Be("Custard Filling was added to In-House, made from Custard, with 5% weight loss.");
        var made = state.Ingredients.Should().ContainSingle(m => m.Name == "Custard Filling").Subject;
        made.Should().BeEquivalentTo(new { Source = RawMaterialSource.Made, CategoryId = inHouseId, WeightLossPercent = 5m, SubRecipeId = (int?)custardId });
        state.Dependents.MadeIngredients.Should().Equal(new MadeIngredientUse(made.Id, "Custard Filling"));

        var opened = new List<int>();
        using var subscription = state.Dependents.RawMaterialOpenRequests.Subscribe(opened.Add);
        await state.Dependents.OpenRawMaterialCommand.ExecuteAsync(made.Id);
        opened.Should().Equal(made.Id);
    });

    [Test]
    public Task Make_In_House_Ingredient_leaves_a_recipe_a_product_uses_and_the_product_as_they_are() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 1);
        var ubeId = await AddIngredientAsync("Ube", costPerGram: 0.2m);
        var milkId = await AddIngredientAsync("Milk", costPerGram: 0.1m);
        var baseId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Ube Base", RoleId = fillingRoleId }, [(ubeId, 300m), (milkId, 100m)], Cancellation);
        var productId = await AddProductAsync("Ube Bun");
        await SaveRecipeAsync(productId, new RecipeDraft([], [new LinkedUsageDraft(baseId, UsageAuthoredField.WeightPerPiece, 20m)]));
        await MadeCategoryIdAsync();
        var state = await OpenedStateAsync(baseId);
        string? message = null;
        state.View.List.PromptForMadeIngredient.RegisterHandler(interaction =>
        {
            message = interaction.Input.Message;
            interaction.SetOutput(new ChoicePromptResult("Ube Filling", 0, 0m));
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(baseId)).Single(i => i.Header == "Make In-House Ingredient…"));

        state.ErrorMessage.Should().BeNull();
        message.Should().Contain("Made from Ube Base, which stays in Sub-Recipes");
        state.SuccessMessage.Should().Be("Ube Filling was added to In-House, made from Ube Base, with 0% weight loss.");
        state.SelectedRow!.Id.Should().Be(baseId, "it stays on the list, and on the form");
        state.Batch.Lines.Select(l => (l.Ingredient!.Name, l.Grams)).Should().Equal(("Ube", 300m), ("Milk", 100m));
        state.Batch.BatchCost.Should().Be(70m, "₱60 of ube and ₱10 of milk, as before");
        state.Dependents.Products.Select(p => p.Name).Should().Equal("Ube Bun");
        state.Dependents.MadeIngredients.Select(m => m.Name).Should().Equal("Ube Filling");
        state.History.IsDirty.Should().BeFalse("the form shows it as it is saved");
        await using var dbContext = CreateDbContext();
        (await dbContext.ProductVersions.AnyAsync(v => v.ProductId == productId, Cancellation)).Should().BeFalse("nothing about Ube Bun changed");
    });

    [Test]
    public Task Make_In_House_Ingredient_waits_for_the_forms_changes_and_needs_a_Made_category() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 1);
        var custardId = await AddRecipeAsync("Custard", fillingRoleId);
        var flanId = await AddRecipeAsync("Leche Flan", fillingRoleId);
        var state = await OpenedStateAsync(custardId);
        var asked = 0;
        state.View.List.PromptForMadeIngredient.RegisterHandler(interaction =>
        {
            asked++;
            interaction.SetOutput(null);
        });
        Edit(state, () => state.EditingName = "Custard Base");

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(custardId)).Single(i => i.Header == "Make In-House Ingredient…"));

        state.ErrorMessage.Should().Be("Save Custard first, or undo its changes: the made ingredient is made from it as it is saved.");

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(flanId)).Single(i => i.Header == "Make In-House Ingredient…"));

        state.ErrorMessage.Should().Be(MadeIngredientPrompt.NoMadeCategoryMessage);
        asked.Should().Be(0);
        state.View.List.Rows.Should().HaveCount(2);
    });

    [Test]
    public Task The_headers_Make_In_House_Ingredient_makes_one_from_the_recipe_showing_once_its_changes_are_saved() => UiThread.RunAsync(async () =>
    {
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 1);
        var custardId = await AddRecipeAsync("Custard", fillingRoleId);
        var inHouseId = await MadeCategoryIdAsync();
        var state = await OpenedStateAsync(custardId);
        var asked = 0;
        state.View.List.PromptForMadeIngredient.RegisterHandler(interaction =>
        {
            asked++;
            interaction.SetOutput(new ChoicePromptResult("Custard Filling", interaction.Input.InitialChoice, interaction.Input.Number!.InitialValue));
        });
        Edit(state, () => state.EditingName = "Custard Base");

        state.MakeInHouseIngredientCommand.CanExecute().Should().BeTrue("a recipe is showing");
        await state.MakeInHouseIngredientCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("Save Custard first, or undo its changes: the made ingredient is made from it as it is saved.");
        asked.Should().Be(0);

        await state.UndoCommand.ExecuteAsync();
        await state.MakeInHouseIngredientCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        asked.Should().Be(1);
        state.SuccessMessage.Should().Be("Custard Filling was added to In-House, made from Custard, with 3% weight loss.");
        state.Ingredients.Should().ContainSingle(m => m.Name == "Custard Filling").Which.Should().BeEquivalentTo(
            new { CategoryId = inHouseId, WeightLossPercent = 3m, SubRecipeId = (int?)custardId });
        state.Dependents.MadeIngredients.Select(m => m.Name).Should().Equal("Custard Filling");

        await state.NewCommand.ExecuteAsync();
        state.View.Form!.MakeInHouseIngredientCommand.CanExecute().Should().BeFalse("a new sub-recipe is not saved yet");
    });

    [Test]
    public Task A_new_made_ingredients_recipe_asks_for_the_ingredient_on_its_first_Save_and_opens_it_on_Raw_Materials() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Filling", sortOrder: 1);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        await MadeCategoryIdAsync();
        var syrupsId = await MadeCategoryIdAsync("Syrups");
        var state = await LoadedStateAsync();
        var prompts = new List<ChoicePromptRequest>();
        state.View.List.PromptForMadeIngredient.RegisterHandler(interaction =>
        {
            prompts.Add(interaction.Input);
            interaction.SetOutput(new ChoicePromptResult("Simple Syrup", interaction.Input.InitialChoice, interaction.Input.Number!.InitialValue));
        });
        var opened = new List<int>();
        using var subscription = state.View.RawMaterialOpenRequests.Subscribe(opened.Add);

        // Raw Materials' New Made Ingredient Here, on Syrups: Sub-Recipes starts its recipe once it's loaded.
        state.View.StartNewForMadeIngredient(syrupsId);
        await state.View.LoadCommand.ExecuteAsync();

        var form = state.View.Form!;
        form.HeaderTitle.Should().Be("New recipe for a made ingredient");
        form.EditingId.Should().Be(0);
        state.View.List.SubRecipeTree.PendingSubRecipe.Should().NotBeNull("its name is typed in the list, as New's is");
        form.EditingName = "Syrup Base";
        form.Batch.Lines.Add(new IngredientLineRow { IngredientId = sugarId, Grams = 1000m });

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        var asked = prompts.Should().ContainSingle().Subject;
        asked.InitialValue.Should().Be("Syrup Base", "the name starts as the recipe's");
        asked.Choices[asked.InitialChoice].Should().Be("Syrups", "the Made folder New Made Ingredient was selected in, not In-House");
        var made = form.Ingredients.Should().ContainSingle(m => m.Name == "Simple Syrup").Subject;
        made.Should().BeEquivalentTo(new { CategoryId = syrupsId, WeightLossPercent = 3m, SubRecipeId = (int?)form.EditingId });
        opened.Should().Equal([made.Id], "the made ingredient opens on Raw Materials");

        Edit(form, () => form.EditingName = "Sugar Syrup Base");
        await form.SaveCommand.ExecuteAsync();

        prompts.Should().ContainSingle("only the first Save asks");
    });

    [Test]
    public Task A_new_made_ingredients_recipe_stays_saved_when_the_prompt_is_cancelled_and_New_drops_one_still_waiting() => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Filling", sortOrder: 1);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        var inHouseId = await MadeCategoryIdAsync();
        var state = await LoadedStateAsync();
        var prompts = 0;
        state.View.List.PromptForMadeIngredient.RegisterHandler(interaction =>
        {
            prompts++;
            interaction.SetOutput(null);
        });
        var opened = new List<int>();
        using var subscription = state.View.RawMaterialOpenRequests.Subscribe(opened.Add);

        state.View.StartNewForMadeIngredient(inHouseId);
        await state.View.LoadCommand.ExecuteAsync();
        var form = state.View.Form!;
        form.EditingName = "Syrup Base";
        form.Batch.Lines.Add(new IngredientLineRow { IngredientId = sugarId, Grams = 1000m });

        await form.SaveCommand.ExecuteAsync();

        prompts.Should().Be(1);
        form.SuccessMessage.Should().Be("Syrup Base was saved.", "the recipe stays saved");
        state.View.List.Rows.Select(r => r.Name).Should().Equal("Syrup Base");
        form.Ingredients.Should().NotContain(m => m.Name == "Syrup Base");
        opened.Should().BeEmpty();

        Edit(form, () => form.EditingName = "Sugar Syrup Base");
        await form.SaveCommand.ExecuteAsync();
        prompts.Should().Be(1, "it is asked once");

        // New before the load that would start one: New is the later word.
        state.View.StartNewForMadeIngredient(inHouseId);
        await state.View.NewCommand.ExecuteAsync();
        await state.View.LoadCommand.ExecuteAsync();

        state.View.Form!.HeaderTitle.Should().Be("New sub-recipe");
    });

    // The Menu's New Sub-Recipe opens the screen and starts one in one go.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task New_before_the_first_load_ends_has_its_row_in_the_list_to_name(bool isLoading) => UiThread.RunAsync(async () =>
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var state = CreateState(null);
        var load = isLoading ? state.View.LoadCommand.ExecuteAsync() : Task.CompletedTask;

        await state.View.NewCommand.ExecuteAsync();

        state.View.List.TreeNameEdit.Should().NotBeNull();
        await load;
        state.View.List.TreeNameEdit.Should().NotBeNull();
    });

    [Test]
    public Task F2_and_Del_do_what_the_menu_shows_for_the_one_row_picked() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var glazeRoleId = await AddRoleAsync("Glaze", sortOrder: 2);
        var pandesalId = await AddRecipeAsync("Pandesal Dough", doughRoleId);
        var ensaymadaId = await AddRecipeAsync("Ensaymada Dough", doughRoleId);
        var state = await LoadedStateAsync();
        var pandesal = state.View.List.SubRecipeTree.Find(pandesalId)!;

        state.View.List.SelectedTreeNode = pandesal;
        state.View.List.TreeShortcut("F2").Should().Match<TreeMenuItem>(i => i.Command == state.View.List.RenameSubRecipeCommand && i.Parameter == pandesal);
        state.View.List.TreeShortcut("Del").Should().Match<TreeMenuItem>(i => i.Command == state.View.List.DeleteSubRecipeCommand && i.Parameter == pandesal);

        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Folder(glazeRoleId);
        state.View.List.TreeShortcut("F2")!.Command.Should().BeSameAs(state.View.List.RenameRoleCommand);
        state.View.List.TreeShortcut("Del")!.Command.Should().BeSameAs(state.View.List.DeleteRoleCommand);

        state.View.List.SelectedTreeNode = pandesal;
        state.View.List.SelectedTreeNodes.Add(state.View.List.SubRecipeTree.Find(ensaymadaId)!);
        state.View.List.TreeShortcut("Del").Should().BeNull("with several picked, a key could take the wrong one");
    });

    [Test]
    public Task Picking_a_row_picks_its_sub_recipe_and_one_opened_from_elsewhere_is_picked_alone() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var pandesalId = await AddRecipeAsync("Pandesal Dough", doughRoleId);
        var ensaymadaId = await AddRecipeAsync("Ensaymada Dough", doughRoleId);
        var spanishId = await AddRecipeAsync("Spanish Bread Dough", doughRoleId);
        var state = await LoadedStateAsync();

        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Find(pandesalId);
        state.SelectedRow!.Id.Should().Be(pandesalId);

        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Folder(doughRoleId);
        state.SelectedRow!.Id.Should().Be(pandesalId, "a folder picked leaves the sub-recipe showing");

        state.View.List.SelectedTreeNode = state.View.List.SubRecipeTree.Find(pandesalId);
        state.View.List.SelectedTreeNodes.Add(state.View.List.SubRecipeTree.Find(ensaymadaId)!);
        state.OpenRecord(spanishId);

        state.View.List.SelectedTreeNodes.Should().Equal(state.View.List.SubRecipeTree.Find(spanishId)!);
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.SubRecipeTree.Find(spanishId));
    });

    [Test]
    public Task The_folders_left_closed_stay_closed_next_time_and_a_new_role_opens() => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var store = new InMemoryViewStateStore();
        (await LoadedStateAsync(store)).View.Dispose();
        store.WriteCount.Should().Be(0, "nothing opened or closed is nothing to remember");
        var first = await LoadedStateAsync(store);

        first.View.List.SubRecipeTree.Folder(doughRoleId)!.IsExpanded = false;

        var doughKey = doughRoleId.ToString(CultureInfo.InvariantCulture);
        await Settle.EventuallyAsync(
            () => store.ReadList(SubRecipesList.ClosedFoldersKey)?.Contains(doughKey) == true,
            () => string.Join(", ", store.ReadList(SubRecipesList.ClosedFoldersKey) ?? []));
        first.View.Dispose();

        var glazeRoleId = await AddRoleAsync("Glaze", sortOrder: 3);
        var next = await LoadedStateAsync(store);
        next.View.List.SubRecipeTree.Folder(doughRoleId)!.IsExpanded.Should().BeFalse();
        next.View.List.SubRecipeTree.Folder(fillingRoleId)!.IsExpanded.Should().BeTrue();
        next.View.List.SubRecipeTree.Folder(glazeRoleId)!.IsExpanded.Should().BeTrue("a role new since opens, as every folder first did");

        // One closed just before the app closes is written as it closes.
        next.View.List.SubRecipeTree.Folder(fillingRoleId)!.IsExpanded = false;
        next.View.Dispose();
        store.ReadList(SubRecipesList.ClosedFoldersKey).Should().Contain(fillingRoleId.ToString(CultureInfo.InvariantCulture));
    });

    private static IEnumerable<string> Headers(IEnumerable<TreeMenuItem> menu) => menu.Where(i => !i.IsSeparator).Select(i => i.Header);

    /// <summary>The sub-recipe's menu's Move To item for <paramref name="role"/>.</summary>
    private static TreeMenuItem MoveToItem(SubRecipeForm state, int subRecipeId, string role) =>
        state.View.List.TreeMenuFor(state.View.List.SubRecipeTree.Find(subRecipeId)).Single(i => i.Header == "Move to").Items.Single(i => i.Header == role);

    /// <summary>Runs the item's command with its parameter, as the menu does when it's clicked, and waits for it to finish.</summary>
    [Test]
    public Task Picking_another_sub_recipe_over_unsaved_changes_opens_it_in_a_tab_of_its_own_and_asks_nothing() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var plainId = await AddRecipeAsync("Plain Dough", doughId);
        var state = await OpenedStateAsync(sweetId);
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.Cancel);
        state.EditingName = "Sweeter Dough";

        Click(state, state.View.List.SubRecipeTree.Find(plainId)!);
        var plain = state.View.Form!;
        await Settle.UntilAsync(plain, () => plain.SelectedRow?.Id == plainId && plain.EditingName == "Plain Dough", () => $"name={plain.EditingName}");

        asked.Should().BeEmpty("the changes stay in their own tab: nothing is left");
        plain.Should().NotBeSameAs(state);
        state.SelectedRow!.Id.Should().Be(sweetId);
        state.EditingName.Should().Be("Sweeter Dough");
        state.History.IsDirty.Should().BeTrue();
        state.View.Tabs.All.Select(tab => tab.Form).Should().Equal(state, plain);
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.SubRecipeTree.Find(plainId), "the list follows the tab showing");
    });

    [Test]
    public Task A_pick_takes_the_form_showing_once_its_changes_may_go_and_one_open_in_another_tab_shows_there() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var plainId = await AddRecipeAsync("Plain Dough", doughId);
        var softId = await AddRecipeAsync("Soft Dough", doughId);
        var state = await LoadedStateAsync();
        var view = state.View;
        view.OpensInPlace = true;
        var answer = UnsavedChangesAnswer.Cancel;
        state.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(answer));

        Click(state, view.List.SubRecipeTree.Find(sweetId)!);
        await Settle.UntilAsync(state, () => state.SelectedRow?.Id == sweetId && state.EditingName.EndsWith("Dough", StringComparison.Ordinal));
        state.EditingName = "Typed";
        Click(state, view.List.SubRecipeTree.Find(plainId)!);
        await Settle.UntilAsync(state, () => view.List.SelectedTreeNode == view.List.SubRecipeTree.Find(sweetId));
        (view.Tabs.All.Count, state.SelectedRow?.Id, state.EditingName).Should().Be((1, sweetId, "Typed"), "Cancel stays");

        answer = UnsavedChangesAnswer.DontSave;
        Click(state, view.List.SubRecipeTree.Find(plainId)!);
        await Settle.UntilAsync(state, () => state.SelectedRow?.Id == plainId && state.EditingName.EndsWith("Dough", StringComparison.Ordinal));
        (view.Tabs.All.Count, view.Form).Should().Be((1, state));

        // The window's +, and a pick there.
        var other = view.ShowBlank(_ => true).Form;
        Click(state, view.List.SubRecipeTree.Find(softId)!);
        await Settle.UntilAsync(other, () => other.SelectedRow?.Id == softId && other.EditingName.EndsWith("Dough", StringComparison.Ordinal));
        Click(state, view.List.SubRecipeTree.Find(plainId)!);
        view.Form.Should().BeSameAs(state);
        (view.Tabs.All.Count, other.EditingName).Should().Be((2, "Soft Dough"));
    });

    // The tab's record is the one picked from the pick on, before its details are read: it's what the tab's address names,
    // and a link opening another sub-recipe in the tab otherwise put the one before's address in the history.
    [Test]
    public Task A_tab_is_for_the_sub_recipe_picked_from_the_pick_on() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var plainId = await AddRecipeAsync("Plain Dough", doughId);
        var state = await OpenedStateAsync(sweetId);
        var view = state.View;

        view.OpenRecord(plainId);

        view.Form.Should().BeSameAs(state, "it takes its place");
        state.RecordId.Should().Be(plainId, "picked, its details not read yet");
        view.Tabs.Holding(plainId)!.Form.Should().BeSameAs(state);
        view.Tabs.Holding(sweetId).Should().BeNull();
        await Settle.UntilAsync(state, () => state.EditingName == "Plain Dough");
        state.RecordId.Should().Be(plainId);
    });

    [Test]
    [Arguments(UnsavedChangesAnswer.Save, "Sweeter Dough", true)]
    [Arguments(UnsavedChangesAnswer.DontSave, "Sweet Dough", true)]
    [Arguments(UnsavedChangesAnswer.Cancel, "Sweet Dough", false)]
    public Task Closing_a_tab_with_changes_asks_about_them_first(UnsavedChangesAnswer answer, string savedName, bool closes) => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var plainId = await AddRecipeAsync("Plain Dough", doughId);
        var state = await OpenedStateAsync(sweetId);
        var view = state.View;
        var asked = AnswerUnsavedChanges(state, answer);
        state.EditingName = "Sweeter Dough";
        Click(state, view.List.SubRecipeTree.Find(plainId)!);
        var sweetTab = view.Tabs.Holding(sweetId)!;

        (await view.CloseTabAsync(sweetTab)).Should().Be(closes);

        asked.Should().ContainSingle().Which.Should().StartWith("Save changes to Sweeter Dough?");
        view.Tabs.All.Contains(sweetTab).Should().Be(!closes);
        (await NameOfAsync(sweetId)).Should().Be(savedName);
        if (!closes)
        {
            view.Tabs.Active.Should().BeSameAs(sweetTab, "it is shown, so the question is about the form in view");
            state.EditingName.Should().Be("Sweeter Dough");
        }
    });

    [Test]
    public Task Closing_a_tab_with_nothing_unsaved_asks_nothing_and_shows_the_one_before() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var plainId = await AddRecipeAsync("Plain Dough", doughId);
        var state = await OpenedStateAsync(sweetId);
        var view = state.View;
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.Cancel);
        view.Keep(view.Tabs.Active!);
        Click(state, view.List.SubRecipeTree.Find(plainId)!);

        (await view.CloseTabAsync(view.Tabs.Active!)).Should().BeTrue();

        asked.Should().BeEmpty();
        view.Form.Should().BeSameAs(state);
        view.List.SelectedTreeNode.Should().BeSameAs(view.List.SubRecipeTree.Find(sweetId), "the list follows the tab showing");
    });

    [Test]
    public Task New_over_unsaved_changes_opens_a_new_tab_and_keeps_them() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var state = await OpenedStateAsync(sweetId);
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.Cancel);
        state.EditingName = "Sweeter Dough";

        await state.NewCommand.ExecuteAsync();

        asked.Should().BeEmpty();
        state.View.Form.Should().NotBeSameAs(state);
        state.View.Form!.EditingId.Should().Be(0);
        state.SelectedRow!.Id.Should().Be(sweetId);
        state.EditingName.Should().Be("Sweeter Dough");
    });

    [Test]
    public Task Leaving_the_screen_without_saving_puts_the_form_back_as_it_was_saved() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var sweetId = await AddRecipeAsync("Sweet Dough", doughId);
        var state = await OpenedStateAsync(sweetId);
        AnswerUnsavedChanges(state, UnsavedChangesAnswer.DontSave);
        state.EditingName = "Sweeter Dough";

        (await state.ResolveUnsavedChangesAsync(revert: true)).Should().BeTrue();

        await Settle.UntilAsync(state, () => state.EditingName == "Sweet Dough" && !state.History.IsDirty, () => $"name={state.EditingName}");
        state.SelectedRow!.Id.Should().Be(sweetId);
        (await NameOfAsync(sweetId)).Should().Be("Sweet Dough");
    });

    // No puts a new sub-recipe back blank. What's typed into it next has to count, or it's lost with no question asked.
    [Test]
    public Task What_is_typed_after_no_on_a_new_sub_recipe_counts_as_unsaved() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.DontSave);
        state.EditingName = "Sweet Dough";
        (await state.ResolveUnsavedChangesAsync(revert: true)).Should().BeTrue();
        state.EditingName.Should().BeEmpty();
        state.History.IsDirty.Should().BeFalse();

        state.EditingName = "Sweeter Dough";

        state.History.IsDirty.Should().BeTrue();
        await state.ResolveUnsavedChangesAsync(revert: false);
        asked.Should().HaveCount(2);
    });

    /// <summary>Answers the question about unsaved changes with <paramref name="answer"/>, collecting each question asked.</summary>
    private static List<string> AnswerUnsavedChanges(SubRecipeForm state, UnsavedChangesAnswer answer)
    {
        List<string> asked = [];
        state.ConfirmUnsavedChanges.RegisterHandler(context =>
        {
            asked.Add(context.Input);
            context.SetOutput(answer);
        });
        return asked;
    }

    /// <summary>A click on <paramref name="row"/>, as the tree makes one: the rows picked replaced by it.</summary>
    private static void Click(SubRecipeForm state, object row)
    {
        state.View.List.SelectedTreeNodes.Clear();
        state.View.List.SelectedTreeNodes.Add(row);
    }

    private async Task<string> NameOfAsync(int subRecipeId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubRecipes.Where(s => s.Id == subRecipeId).Select(s => s.Name).SingleAsync(Cancellation);
    }

    private static async Task RunAsync(TreeMenuItem item)
    {
        switch (item.Command)
        {
            case ScreenCommand<IReadOnlyList<SubRecipeMove>> move:
                await move.ExecuteAsync((IReadOnlyList<SubRecipeMove>)item.Parameter!);
                break;
            case ScreenCommand<SubRecipeLeafNode> onSubRecipe:
                await onSubRecipe.ExecuteAsync((SubRecipeLeafNode)item.Parameter!);
                break;
            case ScreenCommand<SubRecipeFolderNode?> onFolder:
                // New Sub-Recipe, on the list's empty space, has no folder.
                await onFolder.ExecuteAsync((SubRecipeFolderNode?)item.Parameter);
                break;
            case ScreenCommand plain:
                await plain.ExecuteAsync();
                break;
            default:
                throw new InvalidOperationException($"'{item.Header}' runs nothing a test knows how to wait for.");
        }
    }

    /// <summary>One finished change, as the fields and line tables bracket a gesture in the app.</summary>
    private static void Edit(SubRecipeForm state, Action change)
    {
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        change();
        recorder.EndUndoStep();
    }

    /// <summary>A recipe of 100 g of one ingredient, in <paramref name="roleId"/>.</summary>
    private async Task<int> AddRecipeAsync(string name, int roleId)
    {
        var ingredientId = await AddIngredientAsync($"{name} Ingredient");
        return await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = name, RoleId = roleId }, [(ingredientId, 100m)], Cancellation);
    }

    /// <summary>A packaging set of one box, in the Packaging role <paramref name="roleId"/>.</summary>
    private async Task<int> AddPackagingSetAsync(string name, int roleId)
    {
        var pieceId = await GetOrCreateUnitOfMeasureAsync("piece", "pc");
        int boxId;
        await using (var dbContext = CreateDbContext())
        {
            var box = new RawMaterial
            {
                Type = RawMaterialType.Packaging,
                Name = $"{name} Box",
                Category = new RawMaterialCategory { Name = $"{name} Boxes", Type = RawMaterialCategoryType.Packaging },
                BaseUnitId = pieceId,
            };
            dbContext.RawMaterials.Add(box);
            await dbContext.SaveChangesAsync(Cancellation);
            boxId = box.Id;
        }

        return await new SubRecipeRepository(CreateDbContextFactory()).SaveStandalonePackagingAsync(
            new SubRecipe { Name = name, RoleId = roleId }, [(boxId, null, 1m)], Cancellation);
    }

    private async Task<int> RoleOfAsync(int subRecipeId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubRecipes.Where(s => s.Id == subRecipeId).Select(s => s.RoleId).SingleAsync(Cancellation);
    }

    private async Task<SubRecipeForm> LoadedStateAsync(IViewStateStore? viewStateStore = null)
    {
        var state = CreateState(viewStateStore);
        await state.LoadCommand.ExecuteAsync();
        return state;
    }

    /// <summary>The screen with <paramref name="subRecipeId"/> open on the form, its lines in.</summary>
    private async Task<SubRecipeForm> OpenedStateAsync(int subRecipeId)
    {
        var state = await LoadedStateAsync();
        state.OpenRecord(subRecipeId);
        await Settle.UntilAsync(state,
            () => state.SelectedRow?.Id == subRecipeId && state.Batch.Lines.Count > 0 && !state.History.IsDirty,
            () => $"lines={state.Batch.Lines.Count}");
        return state;
    }

    private SubRecipeForm CreateState(IViewStateStore? viewStateStore)
    {
        var factory = CreateDbContextFactory();

        return SubRecipesViews.Create(factory, CreateUnitOfWork(), viewStateStore).Form!;
    }
}
