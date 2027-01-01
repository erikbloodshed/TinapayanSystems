using System.Windows.Input;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Presentation.Products;

namespace TinapayanRMS.Presentation.Tests.Products;

/// <summary>
/// The Products list's right-click menus, its keys, its selection and its category filter: what each menu offers a
/// product, several products, a folder and the list itself, and what each item does, run as the menu runs it. Moves,
/// renames and folders save at once; the notice of a move can take it back; the folders left open open again next time.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class ProductsStateTreeTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_products_menu_moves_it_to_any_folder_or_the_top_and_offers_what_else_can_be_done_with_it() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        await AddFolderAsync("Cakes");
        var bakeryId = await AddFolderAsync("Bakery");
        var rollsId = await AddFolderAsync("Rolls", bakeryId);
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        var leaf = state.View.List.ProductTree.Find(mamonId)!;
        state.View.List.SelectedTreeNode = leaf;

        var menu = state.View.List.TreeMenuFor(leaf);

        Headers(menu).Should().Equal("Move to", "Cut", "Paste", "Apply Costing Defaults…", "Add Tags…", "Remove Tags…", "Print", "Rename", "Clone…", "Create Variant…", "Delete");
        menu.Single(i => i.Header == "Cut").Gesture.Should().Be("Ctrl+X");
        menu.Single(i => i.Header == "Paste").Should().Match<TreeMenuItem>(i => i.Gesture == "Ctrl+V" && !i.IsEnabled, "nothing is cut yet");
        menu.Single(i => i.Header == "Rename").Gesture.Should().Be("F2");
        menu.Single(i => i.Header == "Delete").Gesture.Should().Be("Del");
        var moveTo = menu.Single(i => i.Header == "Move to").Items;
        Headers(moveTo).Should().Equal("Products", "Bakery", "Breads", "Cakes");
        Headers(moveTo.Single(i => i.Header == "Bakery").Items).Should().Equal(["Bakery", "Rolls"], "a folder with folders in it is a submenu, itself first");
        moveTo.Single(i => i.Header == "Breads").IsEnabled.Should().BeFalse("it is in that folder already");
        moveTo[0].IsEnabled.Should().BeTrue("the top of the list is a place too");

        await RunAsync(moveTo.Single(i => i.Header == "Bakery").Items.Single(i => i.Header == "Rolls"));
        (await FolderOfAsync(mamonId)).Should().Be(rollsId);
        state.View.List.MoveNotice.Should().Be("Moved Mamon to Bakery › Rolls");

        // To the top, then it's the top that's greyed.
        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Move to").Items[0]);
        (await FolderOfAsync(mamonId)).Should().BeNull();
        state.View.List.MoveNotice.Should().Be("Moved Mamon to Products");
        state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Move to").Items[0].IsEnabled.Should().BeFalse();
    });

    [Test]
    public Task A_drop_moves_products_or_a_folder_onto_a_folder_and_gives_the_first_back_to_bring_into_view() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        IListTreeScreen screen = state.View.List;
        var mamon = state.View.List.ProductTree.Find(mamonId)!;
        var breads = state.View.List.ProductTree.Folder(breadsId)!;
        var cakes = state.View.List.ProductTree.Folder(cakesId)!;
        var top = state.View.List.ProductTree.Top;

        screen.CanDrag(mamon).Should().BeTrue();
        screen.CanDrag(cakes).Should().BeTrue("a folder is dragged with all it holds");
        screen.CanDrop([mamon, cakes], top).Should().BeTrue("Cakes is there already, but Mamon is not");
        screen.CanDrag(state.View.List.ProductTree.DeletedFolder).Should().BeFalse("Deleted is fixed");
        screen.CanDrop([mamon], breads).Should().BeFalse("it is there already");
        screen.CanDrop([mamon], state.View.List.ProductTree.DeletedFolder).Should().BeFalse("nothing is dropped into Deleted");
        screen.CanDrop([mamon], cakes).Should().BeTrue();

        (await DropAsync(state, [mamon], cakes)).Should().BeSameAs(mamon, "its row keeps its node, in its new folder");

        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
        cakes.Products.Should().ContainSingle();
        state.View.List.MoveNotice.Should().Be("Moved Mamon to Cakes");
        (await DropAsync(state, [mamon], cakes)).Should().BeNull("a drop that moves nothing has no row to show");

        // A folder dropped in another takes what it holds there.
        screen.CanDrop([cakes], cakes).Should().BeFalse("a folder does not go inside itself");
        (await DropAsync(state, [cakes], breads)).Should().BeSameAs(cakes);

        state.ErrorMessage.Should().BeNull();
        (await FolderOfAsync(mamonId)).Should().Be(cakesId, "a product goes with its folder");
        state.View.List.MoveNotice.Should().Be("Moved Cakes to Breads");
        breads.Folders.Should().Contain(cakes);

        await state.View.List.UndoMoveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
        state.View.List.ProductTree.Top.Folders.Should().Contain(cakes, "Undo restores the folder with it");
    });

    [Test]
    public Task A_drop_made_while_a_move_is_still_saving_does_nothing() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var pastriesId = await AddFolderAsync("Pastries");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        IListTreeScreen screen = state.View.List;

        // Breads into Pastries: it saves, then reads the list again. A drop meanwhile would be judged against the list as
        // it was, and the two would take each other's Undo.
        var folderMove = state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([], [new ProductFolderMove(breadsId, pastriesId)]));
        state.View.List.MoveCommand.CanExecute(null!).Should().BeFalse("the folder's move is under way, as a drop would find it");
        (await screen.DropAsync([state.View.List.ProductTree.Find(mamonId)!], state.View.List.ProductTree.Folder(cakesId))).Should().BeNull("a move is still saving");
        await folderMove;

        state.ErrorMessage.Should().BeNull();
        (await FolderOfAsync(mamonId)).Should().Be(breadsId, "the drop did nothing: Mamon went with its folder alone");
    });

    [Test]
    public Task Cut_marks_the_products_picked_and_Paste_on_a_folder_moves_them_there_with_Undo() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var ensaymadaId = await SaveProductAsync("Ensaymada", breadsId);
        var state = await LoadedStateAsync();
        var tree = state.View.List.ProductTree;
        var cakes = tree.Folder(cakesId)!;
        state.View.List.SelectedTreeNode = tree.Find(mamonId);
        state.View.List.SelectedTreeNodes.Add(tree.Find(pandesalId)!);

        // Ctrl+X with both picked: the menu of the first, which covers both.
        await RunAsync(state.View.List.TreeShortcut("Ctrl+X")!);

        state.View.List.CutNodes.Should().Equal(tree.Find(mamonId)!, tree.Find(pandesalId)!);
        (await FolderOfAsync(mamonId)).Should().Be(breadsId, "nothing moves until the paste");
        state.View.List.TreeMenuFor(tree.Find(ensaymadaId)).Single(i => i.Header == "Paste").IsEnabled.Should().BeFalse("they are in that folder already");
        var paste = state.View.List.TreeMenuFor(cakes).Single(i => i.Header == "Paste");
        paste.IsEnabled.Should().BeTrue();

        // Ctrl+V with the folder picked: what its menu's Paste does.
        state.View.List.SelectedTreeNode = cakes;
        state.View.List.TreeShortcut("Ctrl+V").Should().Match<TreeMenuItem>(i => i.Command == state.View.List.PasteCommand && i.Parameter == cakes);
        await RunAsync(paste);

        state.ErrorMessage.Should().BeNull();
        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
        (await FolderOfAsync(pandesalId)).Should().Be(cakesId);
        (await FolderOfAsync(ensaymadaId)).Should().Be(breadsId);
        state.View.List.CutNodes.Should().BeEmpty("a paste uses up the cut");
        state.View.List.MoveNotice.Should().Be("Moved 2 products to Cakes");
        state.View.List.TreeMenuFor(cakes).Single(i => i.Header == "Paste").IsEnabled.Should().BeFalse();

        await state.View.List.UndoMoveCommand.ExecuteAsync();
        (await FolderOfAsync(mamonId)).Should().Be(breadsId);
        await MovesOfferedAgainAsync(state);

        // A folder is cut with all it holds, alone; Esc forgets a cut.
        var breads = tree.Folder(breadsId)!;
        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "Cut"));
        state.View.List.CutNodes.Should().Equal(breads);
        state.View.List.TreeMenuFor(tree.Find(mamonId)).Single(i => i.Header == "Paste").IsEnabled.Should().BeFalse("not inside itself");
        state.View.List.SelectedTreeNode = breads;
        await RunAsync(state.View.List.TreeShortcut("Esc")!);
        state.View.List.CutNodes.Should().BeEmpty();
        (await FolderOfAsync(mamonId)).Should().Be(breadsId);

        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "Cut"));
        await RunAsync(state.View.List.TreeMenuFor(cakes).Single(i => i.Header == "Paste"));
        state.ErrorMessage.Should().BeNull();
        breads.ParentFolder.Should().BeSameAs(cakes);
        (await FolderOfAsync(mamonId)).Should().Be(breadsId, "its products go with it");
        state.View.List.TreeShortcut("Esc").Should().BeNull("there is nothing cut to forget");
    });

    [Test]
    public Task Several_products_picked_move_together_and_the_one_showing_stays_on_the_form() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var sansRivalId = await SaveProductAsync("Sans Rival", cakesId);
        var state = await OpenedStateAsync(mamonId);
        var tree = state.View.List.ProductTree;

        // Ctrl+clicks: the rows join the first, which stays the one showing.
        state.View.List.SelectedTreeNodes.Add(tree.Find(pandesalId)!);
        state.View.List.SelectedTreeNodes.Add(tree.Find(sansRivalId)!);
        state.SelectedProduct!.Id.Should().Be(mamonId);
        state.View.List.SelectedTreeNode.Should().BeSameAs(tree.Find(mamonId));

        var menu = state.View.List.TreeMenuFor(tree.Find(pandesalId));

        Headers(menu).Should().Equal(
            "Move 3 Products to", "Cut 3 Products", "Paste",
            "Apply Costing Defaults to 3 Products…", "Add Tags to 3 Products…", "Remove Tags from 3 Products…", "Print 3 Products", "Delete 3 Products");
        await RunAsync(menu[0].Items.Single(i => i.Header == "Cakes"));

        state.ErrorMessage.Should().BeNull();
        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
        (await FolderOfAsync(pandesalId)).Should().Be(cakesId);
        (await FolderOfAsync(sansRivalId)).Should().Be(cakesId, "it was there already");
        state.View.List.MoveNotice.Should().Be("Moved 2 products to Cakes");
        state.View.List.SelectedTreeProducts.Select(l => l.Product.Id).Should().Equal(mamonId, pandesalId, sansRivalId);
        state.SelectedProduct!.Id.Should().Be(mamonId);
    });

    [Test]
    public Task Apply_Costing_Defaults_sets_the_products_picked_to_them_once_confirmed_and_the_one_showing_follows() => UiThread.RunAsync(async () =>
    {
        await new CostingDefaultsRepository(CreateDbContextFactory()).SetAsync(
            new CostingDefaults { LaborPercent = 35m, OverheadPercent = 25m, AdministrativePercent = 15m, MarkupPercent = 60m }, Cancellation);
        var mamonId = await SaveProductAsync("Mamon", null);
        var pandesalId = await SaveProductAsync("Pandesal", null);
        var costings = new CostingParametersRepository(CreateDbContextFactory());
        await costings.SetAsync(mamonId, 10m, 5m, 5m, 45m, Cancellation);
        await costings.SetAsync(pandesalId, 10m, 5m, 5m, 50m, Cancellation);
        var state = await OpenedStateAsync(mamonId);
        string? asked = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(true);
        });
        state.View.List.SelectedTreeNodes.Add(state.View.List.ProductTree.Find(pandesalId)!);

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(pandesalId)).Single(i => i.Header == "Apply Costing Defaults to 2 Products…"));

        state.ErrorMessage.Should().BeNull();
        asked.Should().StartWith("Set the costing of Mamon and Pandesal to the costing defaults: labor 35%, overhead 25% and administrative 15%?");
        state.SuccessMessage.Should().Be("Costing defaults applied to Mamon and Pandesal. Versions recorded.");
        await Settle.UntilAsync(state,
            () => state.AreDetailsReady && state.Costing.EditingLaborPercent == 35m,
            () => $"ready={state.AreDetailsReady}, labor={state.Costing.EditingLaborPercent}");
        state.Costing.EditingMarkupPercent.Should().Be(45m, "the product showing reads its new costing, its markup its own");
        state.HasUnsavedChanges.Should().BeFalse("its new costing is how it is saved");
        await using var dbContext = CreateDbContext();
        (await dbContext.CostingParameters.Where(c => c.ProductId == pandesalId).Select(c => c.MarkupPercent).SingleAsync(Cancellation)).Should().Be(50m);
    });

    [Test]
    public Task A_folders_menu_adds_to_it_moves_renames_or_deletes_it() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var cakesId = await AddFolderAsync("Cakes");
        var bibingkaId = await SaveProductAsync("Bibingka", holidayId);
        var state = await LoadedStateAsync();
        var tree = state.View.List.ProductTree;

        var menu = state.View.List.TreeMenuFor(tree.Folder(breadsId));

        Headers(menu).Should().Equal(
            "New Product", "New Composite Product", "New Folder", "Move to", "Cut", "Paste", "Print Folder",
            "Rename", "Delete", "Expand All", "Collapse All");
        var moveTo = menu.Single(i => i.Header == "Move to").Items;
        Headers(moveTo).Should().Equal(["Products", "Cakes"], "not itself, nor the folders in it");
        moveTo[0].IsEnabled.Should().BeFalse("it is at the top already");

        await RunAsync(moveTo.Single(i => i.Header == "Cakes"));

        state.ErrorMessage.Should().BeNull();
        tree.Folder(breadsId)!.ParentFolderId.Should().Be(cakesId);
        tree.Folder(holidayId)!.ParentFolderId.Should().Be(breadsId, "the folders in it go too");
        (await FolderOfAsync(bibingkaId)).Should().Be(holidayId);
        state.View.List.MoveNotice.Should().Be("Moved Breads to Cakes");

        await RunAsync(state.View.List.TreeMenuFor(tree.Folder(breadsId)).Single(i => i.Header == "Move to").Items[0]);
        tree.Folder(breadsId)!.ParentFolderId.Should().BeNull("the top of the list is a place too");
    });

    [Test]
    public Task The_lists_own_menu_adds_pastes_at_the_top_and_opens_or_closes_every_folder() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var trialsId = await AddFolderAsync("Trials");
        await AddFolderAsync("Ube", trialsId);
        var mamonId = await SaveProductAsync("Mamon", holidayId);
        var state = await LoadedStateAsync();
        var tree = state.View.List.ProductTree;

        Headers(state.View.List.TreeMenuFor(null)).Should().Equal(
            "New Product", "New Composite Product", "New Folder", "Paste", "Print All Products", "Expand All", "Collapse All");

        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "Collapse All"));
        state.Folders.Select(f => tree.Folder(f.Id)!).Should().OnlyContain(f => !f.IsExpanded);

        await RunAsync(state.View.List.TreeMenuFor(tree.Folder(breadsId)).Single(i => i.Header == "Expand All"));
        new[] { breadsId, holidayId }.Select(id => tree.Folder(id)!).Should().OnlyContain(f => f.IsExpanded, "however deep");
        tree.Folder(trialsId)!.IsExpanded.Should().BeFalse("the folders beside it are left as they were");

        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "Expand All"));
        state.Folders.Select(f => tree.Folder(f.Id)!).Should().OnlyContain(f => f.IsExpanded);

        // What was cut is pasted at the top from the empty space.
        state.View.List.TreeMenuFor(null).Single(i => i.Header == "Paste").IsEnabled.Should().BeFalse("nothing is cut yet");
        await RunAsync(state.View.List.TreeMenuFor(tree.Find(mamonId)).Single(i => i.Header == "Cut"));
        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "Paste"));
        state.ErrorMessage.Should().BeNull();
        (await FolderOfAsync(mamonId)).Should().BeNull();
        state.View.List.MoveNotice.Should().Be("Moved Mamon to Products");
    });

    [Test]
    public Task While_a_move_saves_no_other_move_nor_its_Undo_can_start_from_a_menu() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var pastriesId = await AddFolderAsync("Pastries");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        await state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([new ProductMove(mamonId, cakesId)], []));
        state.View.List.MoveNotice.Should().NotBeNull("there is a move to undo");
        static bool CanRun(ICommand command) => command.CanExecute(null);

        // Breads into Pastries: it saves, then reads the list again. Meanwhile a menu's Move to, a folder's own move,
        // and the notice's Undo are all off, as each would be judged against the list as it was.
        var folderMove = state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([], [new ProductFolderMove(breadsId, pastriesId)]));
        CanRun(state.View.List.MoveCommand).Should().BeFalse();
        CanRun(state.View.List.UndoMoveCommand).Should().BeFalse();

        await folderMove;
        state.ErrorMessage.Should().BeNull();

        // The moves are free again once the folder's move has ended.
        CanRun(state.View.List.MoveCommand).Should().BeTrue();
        CanRun(state.View.List.UndoMoveCommand).Should().BeTrue("the folder's move has a notice to undo");
    });

    [Test]
    public Task A_new_products_place_follows_its_folder_renamed_and_moved_before_its_Save() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var bakeryId = await AddFolderAsync("Bakery");
        var state = await LoadedStateAsync();
        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Folder(breadsId)!).Single(i => i.Header == "New Product"));
        state.View.List.CancelTreeName();
        state.NewProductTag.Should().Be("Goes in Breads");

        // Renamed and moved into Bakery, from another computer, then read again here.
        var folders = new ProductFolderRepository(CreateDbContextFactory());
        await folders.RenameAsync(breadsId, "Bread Rolls", Cancellation);
        await folders.MoveAsync(new ProductFolderMove(breadsId, bakeryId), Cancellation);
        await state.LoadCommand.ExecuteAsync();

        state.NewProductTag.Should().Be("Goes in Bakery › Bread Rolls", "the header says where Save will file it now");
        TypeName(state, "Pan de Coco");
        await state.SaveCommand.ExecuteAsync();
        state.ErrorMessage.Should().BeNull();
        (await ProductNamedAsync("Pan de Coco")).FolderId.Should().Be(breadsId);
    });

    [Test]
    public Task New_Product_Here_starts_a_product_in_the_folder_that_Save_files_there_with_no_category() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var state = await LoadedStateAsync();
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(true));
        var breads = state.View.List.ProductTree.Folder(breadsId)!;
        state.NewProductTag.Should().Be("Goes in Products", "the blank form is a new product too, at the top");

        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "New Product"));

        state.SelectedProduct.Should().BeNull();
        state.EditingCategory.Should().BeNull("a folder is not a category");
        state.NewProductTag.Should().Be("Goes in Breads", "the header says where Save will file it");
        state.History.IsDirty.Should().BeFalse("nothing is typed yet");

        // Revert keeps the folder it was started from.
        state.View.List.CancelTreeName();
        TypeName(state, "Something Else");
        await state.RevertCommand.ExecuteAsync();
        state.EditingName.Should().BeEmpty();
        state.NewProductTag.Should().Be("Goes in Breads");

        TypeName(state, "Pan de Coco");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        var saved = await ProductNamedAsync("Pan de Coco");
        (saved.FolderId, saved.CategoryId).Should().Be((breadsId, (int?)null));
        breads.Products.Select(l => l.Title).Should().Equal("Pan de Coco");
        state.NewProductTag.Should().BeNull("a saved product shows no tag");

        // The view's New (:new) starts one where the list is: here at the top, clicked in its empty space.
        state.View.List.SelectedTreeNode = state.View.List.ProductTree.Top;
        await state.NewCommand.ExecuteAsync();
        state.NewProductTag.Should().Be("Goes in Products");
        state.View.List.CancelTreeName();
        TypeName(state, "Test Loaf");
        await state.SaveCommand.ExecuteAsync();

        (await ProductNamedAsync("Test Loaf")).FolderId.Should().BeNull();
    });

    [Test]
    public Task The_toolbars_New_files_a_product_where_the_row_picked_in_the_list_is() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", cakesId);
        var state = await OpenedStateAsync(mamonId);
        var list = state.View.List;

        async Task<string?> NewFromToolbarAsync(bool isComposite = false)
        {
            await (isComposite ? list.NewCompositeProductInCommand : list.NewProductInCommand).ExecuteAsync(null);
            list.CancelTreeName();
            return state.View.Form!.NewProductTag;
        }

        // The product showing is the row picked: the new one goes in its folder.
        list.SelectedTreeNode.Should().BeSameAs(list.ProductTree.Find(mamonId));
        (await NewFromToolbarAsync()).Should().Be("Goes in Cakes");

        // A folder picked: inside it.
        list.SelectedTreeNode = list.ProductTree.Folder(breadsId);
        (await NewFromToolbarAsync()).Should().Be("Goes in Breads");

        // A composite product the same way.
        list.SelectedTreeNode = list.ProductTree.Folder(breadsId);
        (await NewFromToolbarAsync(isComposite: true)).Should().Be("Goes in Breads");
        state.View.Form!.IsEditingComposite.Should().BeTrue();

        // Nothing picked any more: where the list still is.
        list.SelectedTreeNode = null;
        (await NewFromToolbarAsync()).Should().Be("Goes in Breads");

        // The Deleted folder picked: nowhere, though the view's New, from the Menu, still starts one at the top.
        list.SelectedTreeNode = list.ProductTree.DeletedFolder;
        list.NewProductInCommand.CanExecute(null).Should().BeFalse();
        list.NewCompositeProductInCommand.CanExecute(null).Should().BeFalse();
        list.NewFolderCommand.CanExecute(null).Should().BeFalse();
        list.NewFolderCommand.CanExecute(list.ProductTree.Top).Should().BeTrue("the empty space's menu says where");
        await state.View.NewCommand.ExecuteAsync();
        state.View.Form!.NewProductTag.Should().Be("Goes in Products");
        list.CurrentFolder.IsDeleted.Should().BeFalse("its row is at the top");
    });

    [Test]
    public Task The_current_folder_follows_the_row_picked_and_stays_when_none_is() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", cakesId);
        var state = await LoadedStateAsync();
        var list = state.View.List;
        string Path() => string.Join(" › ", list.CurrentFolder.Path.Select(f => f.Title));
        Path().Should().Be("Products", "it starts at the top");

        list.SelectedTreeNode = list.ProductTree.Folder(holidayId);
        Path().Should().Be("Products › Breads › Holiday");
        list.SelectedTreeNode = list.ProductTree.Find(mamonId);
        Path().Should().Be("Products › Cakes", "a product's is the one it is in");

        // Moved, the product takes the list along; hidden by a search, it leaves it there, and so does a refresh.
        await DropAsync(state, [list.ProductTree.Find(mamonId)!], list.ProductTree.Folder(breadsId));
        Path().Should().Be("Products › Breads");
        list.SearchText = "nothing so named";
        list.SelectedTreeNode.Should().BeNull();
        Path().Should().Be("Products › Breads");
        list.SearchText = string.Empty;

        // The top, picked by a click on the empty space, stays picked though a product shows.
        list.SelectedTreeNode = list.ProductTree.Top;
        list.RefreshTree();
        await state.LoadCommand.ExecuteAsync();
        Path().Should().Be("Products");
        list.TreeMenuFor(list.ProductTree.Top).Should().BeEquivalentTo(list.TreeMenuFor(null), "its menu is the empty space's");

        list.SelectedTreeNode = list.ProductTree.DeletedFolder;
        Path().Should().Be("Products › Deleted");
        state.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task Ctrl_V_with_the_empty_space_picked_pastes_at_the_top() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        var list = state.View.List;
        list.SelectedTreeNode = list.ProductTree.Find(mamonId);
        await RunAsync(list.TreeShortcut("Ctrl+X")!);

        list.SelectedTreeNode = list.ProductTree.Top;
        await RunAsync(list.TreeShortcut("Ctrl+V")!);

        (await FolderOfAsync(mamonId)).Should().BeNull();
        list.TreeShortcut("Del").Should().BeNull("the top is not deleted or renamed");
        list.TreeShortcut("F2").Should().BeNull();
    });

    [Test]
    public Task The_empty_space_is_never_picked_beside_a_row() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var list = state.View.List;
        await RunAsync(list.TreeShortcut("Ctrl+X")!);
        list.SelectedTreeNode = list.ProductTree.Top;

        await RunAsync(list.TreeShortcut("Ctrl+V")!);

        (await FolderOfAsync(mamonId)).Should().BeNull();
        list.SelectedTreeNodes.Should().ContainSingle();
    });

    [Test]
    public Task New_goes_where_the_list_was_as_it_was_asked_for_though_the_question_saves_a_product_elsewhere() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var state = await LoadedStateAsync();
        var view = state.View;
        var list = view.List;
        view.OpensInPlace = true;
        state.ConfirmUnsavedChanges.RegisterHandler(question => question.SetOutput(UnsavedChangesAnswer.Save));

        async Task NewAfterSavingAsync(string typed, Func<Task> newAsync)
        {
            list.SelectedTreeNode = list.ProductTree.Folder(cakesId);
            TypeName(view.Form!, typed);
            list.SelectedTreeNode = list.ProductTree.Folder(breadsId);
            await newAsync();
            (await ProductNamedAsync(typed)).FolderId.Should().Be(cakesId, "it was started there");
            view.Form!.NewProductTag.Should().Be("Goes in Breads");
            list.CurrentFolder.FolderId.Should().Be(breadsId);
            list.CancelTreeName();
        }

        await NewAfterSavingAsync("Mamon", () => list.NewProductInCommand.ExecuteAsync(null));
        await NewAfterSavingAsync("Ensaymada", () => view.NewCommand.ExecuteAsync());
        state.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task Saving_the_product_showing_leaves_the_list_in_the_folder_picked() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", cakesId);
        var state = await OpenedStateAsync(mamonId);
        var list = state.View.List;

        list.SelectedTreeNode = list.ProductTree.Folder(breadsId);
        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        list.SelectedTreeNode.Should().BeSameAs(list.ProductTree.Folder(breadsId));
        list.CurrentFolder.FolderId.Should().Be(breadsId);
    });

    [Test]
    public Task A_blank_tab_shown_again_goes_where_the_list_is_now() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var state = await LoadedStateAsync();
        var view = state.View;
        var first = view.Tabs.Active!;
        view.OpensInPlace = true;
        view.ShowBlank(tab => tab == first).Should().NotBeSameAs(first);
        view.List.SelectedTreeNode = view.List.ProductTree.Folder(breadsId);
        await view.List.NewProductInCommand.ExecuteAsync(null);
        view.List.CancelTreeName();
        view.List.SelectedTreeNode.Should().BeNull();

        view.Show(first);

        first.Form.NewProductTag.Should().Be("Goes in Breads");
    });

    [Test]
    public Task A_blank_new_product_goes_where_the_list_goes_until_something_is_typed() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var state = await LoadedStateAsync();
        var list = state.View.List;
        state.NewProductTag.Should().Be("Goes in Products");

        list.SelectedTreeNode = list.ProductTree.Folder(breadsId);
        state.NewProductTag.Should().Be("Goes in Breads");

        TypeName(state, "Pan de Coco");
        list.SelectedTreeNode = list.ProductTree.Folder(cakesId);
        state.NewProductTag.Should().Be("Goes in Breads", "one started stays where it was");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await ProductNamedAsync("Pan de Coco")).FolderId.Should().Be(breadsId);
        list.CurrentFolder.FolderId.Should().Be(breadsId, "the product saved is the row picked");
    });

    [Test]
    public Task A_new_row_being_named_stays_in_its_folder_though_another_is_picked_meanwhile() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var state = await LoadedStateAsync();
        var list = state.View.List;
        await RunAsync(list.TreeMenuFor(list.ProductTree.Folder(breadsId)).Single(i => i.Header == "New Product"));

        // Leaving the box for another folder: the name typed is being saved as the click picks it.
        var saving = list.CommitTreeNameAsync("Pan de Coco");
        list.SelectedTreeNode = list.ProductTree.Folder(cakesId);
        await saving;

        state.ErrorMessage.Should().BeNull();
        (await ProductNamedAsync("Pan de Coco")).FolderId.Should().Be(breadsId);
    });

    [Test]
    public Task A_folder_deleted_leaves_the_list_in_the_one_it_was_in() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var mamonId = await SaveProductAsync("Mamon", null);
        var state = await OpenedStateAsync(mamonId);
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(true));
        var list = state.View.List;

        list.SelectedTreeNode = list.ProductTree.Folder(holidayId);
        await list.DeleteFolderCommand.ExecuteAsync(list.ProductTree.Folder(holidayId)!);
        list.CurrentFolder.FolderId.Should().Be(breadsId);
        list.SelectedTreeNode.Should().BeSameAs(list.ProductTree.Folder(breadsId));

        // Gone since, deleted on another PC: the top.
        await new ProductFolderRepository(CreateDbContextFactory()).DeleteAsync(breadsId, Cancellation);
        await state.LoadCommand.ExecuteAsync();
        list.CurrentFolder.FolderId.Should().BeNull();
        state.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task Rename_types_the_name_in_place_saves_it_and_leaves_what_else_is_typed_to_save() => UiThread.RunAsync(async () =>
    {
        var mamonId = await SaveProductAsync("Mamon", null);
        var state = await OpenedStateAsync(mamonId);
        TypeDescription(state, "Toasted and sugared");
        var mamon = state.View.List.ProductTree.Find(mamonId)!;

        await RunAsync(state.View.List.TreeMenuFor(mamon).Single(i => i.Header == "Rename"));

        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(mamon, "Mamon"));
        state.View.List.SelectedTreeNode.Should().BeSameAs(mamon);

        await state.View.List.CommitTreeNameAsync("  Mamon Tostado ");
        await state.View.List.CommitTreeNameAsync("Mamon Again");

        state.ErrorMessage.Should().BeNull();
        state.View.List.TreeNameEdit.Should().BeNull();
        var saved = await ProductNamedAsync("Mamon Tostado");
        saved.Description.Should().BeNull("the rename saves the name alone");
        state.Products.Should().NotContain(p => p.Name == "Mamon Again", "leaving the box after Enter saves nothing more");
        state.EditingName.Should().Be("Mamon Tostado");
        state.EditingCloneName.Should().Be("Mamon Tostado Copy", "the clone's name was still the one it started with");
        state.View.List.ProductTree.Find(mamonId)!.Title.Should().Be("Mamon Tostado");
        state.History.IsDirty.Should().BeTrue("the description is still to be saved");

        state.TryUndo().Should().BeTrue();

        state.EditingDescription.Should().BeEmpty();
        state.EditingName.Should().Be("Mamon Tostado", "no undo takes back a rename that is saved");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task Esc_an_empty_name_the_same_name_or_a_search_leave_a_rename_unsaved() => UiThread.RunAsync(async () =>
    {
        var mamonId = await SaveProductAsync("Mamon", null);
        var state = await LoadedStateAsync();
        var mamon = state.View.List.ProductTree.Find(mamonId)!;
        state.View.List.SelectedTreeNode = mamon;

        // F2 does what the menu's Rename does.
        await RunAsync(state.View.List.TreeShortcut("F2")!);
        state.View.List.TreeNameEdit!.Node.Should().BeSameAs(mamon);
        state.View.List.CancelTreeName();
        state.View.List.TreeNameEdit.Should().BeNull();

        await RunAsync(state.View.List.TreeShortcut("F2")!);
        await state.View.List.CommitTreeNameAsync("   ");
        state.View.List.TreeNameEdit.Should().BeNull("an empty name is an Esc");

        await RunAsync(state.View.List.TreeShortcut("F2")!);
        await state.View.List.CommitTreeNameAsync("Mamon");
        state.View.List.TreeNameEdit.Should().BeNull();

        await RunAsync(state.View.List.TreeShortcut("F2")!);
        state.View.List.SearchText = "mam";
        state.View.List.TreeNameEdit.Should().BeNull("a search may hide the row");

        state.View.List.SearchText = string.Empty;
        await RunAsync(state.View.List.TreeShortcut("F2")!);
        state.View.List.Filters.SearchBy = ProductSearchField.Categories;
        state.View.List.TreeNameEdit.Should().BeNull("and so may changing what the search looks in");

        state.ErrorMessage.Should().BeNull();
        (await NameOfAsync(mamonId)).Should().Be("Mamon");
    });

    [Test]
    public Task A_name_refused_shows_why_and_brings_the_box_back_with_it() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        await AddFolderAsync("Cakes");
        await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var state = await LoadedStateAsync();

        // A new product named as another is.
        await state.NewCommand.ExecuteAsync();
        var row = state.View.List.ProductTree.PendingProduct!;
        await state.View.List.CommitTreeNameAsync("Mamon");

        state.ErrorMessage.Should().NotBeNull();
        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(row, "Mamon"));
        state.View.List.ProductTree.PendingProduct.Should().BeSameAs(row);
        state.SelectedProduct.Should().BeNull();
        state.View.List.CancelTreeName();
        state.EditingName.Should().BeEmpty("Esc leaves the new product blank, as New does");
        state.Products.Should().HaveCount(2);

        // A product renamed as another is.
        var pandesal = state.View.List.ProductTree.Find(pandesalId)!;
        await RunAsync(state.View.List.TreeMenuFor(pandesal).Single(i => i.Header == "Rename"));
        await state.View.List.CommitTreeNameAsync("Mamon");

        state.ErrorMessage.Should().NotBeNull();
        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(pandesal, "Mamon"));
        (await NameOfAsync(pandesalId)).Should().Be("Pandesal");
        state.View.List.CancelTreeName();

        // A folder renamed as one beside it is, whatever the case.
        var breads = state.View.List.ProductTree.Folder(breadsId)!;
        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "Rename"));
        await state.View.List.CommitTreeNameAsync("cakes");

        state.ErrorMessage.Should().Be("Products already has a folder named cakes.");
        state.View.List.TreeNameEdit!.Node.Should().BeSameAs(breads);
        state.View.List.TreeNameEdit.InitialText.Should().Be("cakes");
        state.Folders.Select(f => f.Name).Should().Equal("Breads", "Cakes");
    });

    [Test]
    public Task Clone_and_Create_Variant_ask_for_the_new_products_name_and_then_show_it_beside_the_one_it_came_from() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        var answer = (string?)"Mamon Mini";
        TextPromptRequest? asked = null;
        state.View.List.PromptForName.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(answer);
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Clone…"));

        // The clone opens in a tab of its own.
        state.ErrorMessage.Should().BeNull();
        asked!.Title.Should().Be("Clone Product");
        asked.InitialValue.Should().Be("Mamon Copy");
        var clone = state.View.Form!;
        clone.SelectedProduct!.Name.Should().Be("Mamon Mini");
        clone.SelectedProduct.FolderId.Should().Be(breadsId, "a copy goes beside the original, as in a file explorer");
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.ProductTree.Find(clone.SelectedProduct.Id));

        answer = null;
        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Create Variant…"));

        asked.Title.Should().Be("Create Variant");
        state.Products.Should().HaveCount(2, "a cancelled prompt makes nothing");
    });

    [Test]
    public Task New_Folder_names_a_folder_in_place_inside_the_one_it_was_asked_on_and_picks_it() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var state = await LoadedStateAsync();
        var breads = state.View.List.ProductTree.Folder(breadsId)!;

        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "New Folder"));

        var folder = state.View.List.ProductTree.PendingFolder!;
        TitlesIn(breads).Should().Equal("New folder", "Pandesal");
        state.View.List.SelectedTreeNode.Should().BeSameAs(folder);
        state.View.List.TreeNameEdit!.Node.Should().BeSameAs(folder);
        state.View.List.TreeNameEdit.InitialText.Should().Be("New folder");
        state.View.List.TreeNameEdit.Hint.Should().Contain("is not a category");
        state.View.List.TreeMenuFor(folder).Should().BeEmpty();

        await state.LoadCommand.ExecuteAsync();
        TitlesIn(breads).Should().Equal(["New folder", "Pandesal"], "a load keeps it");

        await state.View.List.CommitTreeNameAsync("Holiday");

        state.ErrorMessage.Should().BeNull();
        state.View.List.ProductTree.PendingFolder.Should().BeNull();
        var holiday = await SingleFolderAsync("Holiday");
        holiday.ParentId.Should().Be(breadsId);
        TitlesIn(breads).Should().Equal("Holiday", "Pandesal");
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.ProductTree.Folder(holiday.Id));
        state.Categories.Should().BeEmpty("a folder adds no category");

        // From the list's toolbar, in the folder of the product picked; a name taken there is refused.
        state.View.List.SelectedTreeNode = state.View.List.ProductTree.Find(pandesalId);
        await state.View.List.NewFolderCommand.ExecuteAsync(null);
        state.View.List.ProductTree.PendingFolder!.ParentFolderId.Should().Be(breadsId);
        await state.View.List.CommitTreeNameAsync("holiday");

        state.ErrorMessage.Should().Be("Breads already has a folder named holiday.");
        state.View.List.TreeNameEdit!.InitialText.Should().Be("holiday", "the box comes back with it");
        state.View.List.ProductTree.PendingFolder!.ParentFolderId.Should().Be(breadsId);
        state.View.List.CancelTreeName();

        // From the list's empty space, at the top, whatever is picked.
        state.View.List.SelectedTreeNode = state.View.List.ProductTree.Find(pandesalId);
        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        state.View.List.ProductTree.PendingFolder!.Should().Match<ProductFolderNode>(f => f.ParentFolderId == null);
    });

    [Test]
    [Arguments("New Product", false)]
    [Arguments("New Composite Product", true)]
    public Task The_empty_spaces_new_product_goes_at_the_top_whatever_is_picked(string item, bool isComposite) => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var state = await OpenedStateAsync(await SaveProductAsync("Mamon", breadsId));
        var list = state.View.List;
        list.SelectedTreeNode = list.ProductTree.Folder(breadsId);

        await RunAsync(list.TreeMenuFor(null).Single(i => i.Header == item));

        list.ProductTree.PendingProduct!.Product.Should().Match<Product>(p => p.FolderId == null && p.IsComposite == isComposite);
        list.ProductTree.Top.Children.Should().Contain(list.ProductTree.PendingProduct);
    });

    [Test]
    public Task Products_and_a_folder_dropped_on_the_empty_space_go_to_the_top() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        IListTreeScreen screen = state.View.List;
        var (mamon, holiday) = (state.View.List.ProductTree.Find(mamonId)!, state.View.List.ProductTree.Folder(holidayId)!);

        screen.CanDrop([mamon], null).Should().BeTrue();
        (await DropAsync(state, [mamon], null)).Should().BeSameAs(mamon);
        (await DropAsync(state, [holiday], null)).Should().BeSameAs(holiday);

        (await FolderOfAsync(mamonId)).Should().BeNull();
        (await SingleFolderAsync("Holiday")).ParentId.Should().BeNull();
        screen.CanDrop([mamon], null).Should().BeFalse("it is there already");
        screen.CanDrop([holiday], null).Should().BeFalse();
    });

    [Test]
    public Task Rename_on_a_folder_types_the_name_in_place_and_renames_it_with_nothing_on_the_form_to_save() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var breads = state.View.List.ProductTree.Folder(breadsId)!;
        state.View.List.SelectedTreeNode = breads;

        await RunAsync(state.View.List.TreeShortcut("F2")!);

        state.View.List.TreeNameEdit!.Node.Should().BeSameAs(breads);
        state.View.List.TreeNameEdit.InitialText.Should().Be("Breads");

        await state.View.List.CommitTreeNameAsync("Bread");

        state.ErrorMessage.Should().BeNull();
        (await SingleFolderAsync("Bread")).Id.Should().Be(breadsId);
        state.View.List.ProductTree.Folder(breadsId).Should().BeSameAs(breads);
        breads.Title.Should().Be("Bread");
        breads.Products.Should().ContainSingle();
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task New_Product_Here_names_the_product_in_its_folder_and_saves_it_there_at_once() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var state = await LoadedStateAsync();
        var breads = state.View.List.ProductTree.Folder(breadsId)!;
        state.View.List.SearchText = "nothing like it";

        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "New Product"));

        state.View.List.SearchText.Should().BeEmpty("the search is cleared, so the new row shows");
        var row = state.View.List.ProductTree.PendingProduct!;
        breads.Children.Should().Equal(row);
        state.View.List.SelectedTreeNode.Should().BeSameAs(row);
        state.View.List.TreeNameEdit.Should().Be(new TreeNameEdit(row, "New product"));
        state.View.List.TreeMenuFor(row).Should().BeEmpty();
        state.View.List.SelectedTreeProducts.Should().BeEmpty();
        state.SelectedProduct.Should().BeNull();
        state.History.IsDirty.Should().BeFalse();

        await state.LoadCommand.ExecuteAsync();
        breads.Children.Should().Equal([row], "a load keeps it");
        state.View.List.SelectedTreeNode.Should().BeSameAs(row);

        await state.View.List.CommitTreeNameAsync("Pan de Coco");
        await Settle.UntilAsync(state, () => state.AreDetailsReady, () => $"ready={state.AreDetailsReady}");

        state.ErrorMessage.Should().BeNull();
        var saved = await ProductNamedAsync("Pan de Coco");
        (saved.FolderId, saved.IsComposite).Should().Be((breadsId, false));
        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.ProductVersions.CountAsync(v => v.ProductId == saved.Id, Cancellation)).Should().Be(1, "it is saved as Save saves it");
        }

        state.SelectedProduct!.Id.Should().Be(saved.Id, "the form opens on it");
        state.View.List.ProductTree.PendingProduct.Should().BeNull();
        state.View.List.TreeNameEdit.Should().BeNull();
        breads.Children.Should().Equal(state.View.List.ProductTree.Find(saved.Id)!);
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.ProductTree.Find(saved.Id));
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task A_new_composite_named_in_the_list_keeps_its_row_and_the_name_on_the_form_until_it_can_be_saved() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();
        var tree = state.View.List.ProductTree;

        await state.NewCompositeCommand.ExecuteAsync();

        var row = state.View.List.ProductTree.PendingProduct!;
        tree.Roots.Should().Equal(row, tree.DeletedFolder);
        row.Product.IsComposite.Should().BeTrue();
        state.IsEditingComposite.Should().BeTrue();

        await state.View.List.CommitTreeNameAsync("Pasalubong Box");

        // It needs two products before it can be saved: the name is the form's, unsaved, and the row keeps it.
        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Contain("Pasalubong Box's products");
        state.Products.Should().BeEmpty();
        state.View.List.TreeNameEdit.Should().BeNull();
        state.View.List.ProductTree.PendingProduct.Should().BeSameAs(row);
        row.Title.Should().Be("Pasalubong Box");
        state.View.List.SelectedTreeNode.Should().BeSameAs(row);
        state.EditingName.Should().Be("Pasalubong Box");
        state.History.IsDirty.Should().BeTrue("Save is offered for it");

        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(true));
        await state.RevertCommand.ExecuteAsync();

        state.View.List.ProductTree.PendingProduct.Should().BeNull("put back blank, it has no row");
        tree.Roots.Should().Equal(tree.DeletedFolder);
    });

    [Test]
    public Task Esc_or_an_empty_name_takes_a_new_row_away_and_saves_nothing() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var state = await LoadedStateAsync();
        var breads = state.View.List.ProductTree.Folder(breadsId)!;
        var top = state.View.List.ProductTree.Top;

        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "New Product"));
        state.View.List.CancelTreeName();

        breads.Children.Should().BeEmpty();
        state.View.List.ProductTree.PendingProduct.Should().BeNull();
        state.View.List.TreeNameEdit.Should().BeNull();
        state.View.List.SelectedTreeNode.Should().BeNull();
        state.SelectedProduct.Should().BeNull("the form stays on the blank new product");

        await RunAsync(state.View.List.TreeMenuFor(breads).Single(i => i.Header == "New Product"));
        await state.View.List.CommitTreeNameAsync("  ");
        breads.Children.Should().BeEmpty();

        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        state.View.List.CancelTreeName();
        TitlesIn(top).Should().Equal("Breads", "Deleted");
        state.View.List.ProductTree.PendingFolder.Should().BeNull();
        state.View.List.SelectedTreeNode.Should().BeNull();

        await RunAsync(state.View.List.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        await state.View.List.CommitTreeNameAsync(string.Empty);
        TitlesIn(top).Should().Equal("Breads", "Deleted");

        state.ErrorMessage.Should().BeNull();
        await using var dbContext = CreateDbContext();
        (await dbContext.Products.CountAsync(Cancellation)).Should().Be(0);
        (await dbContext.ProductFolders.CountAsync(Cancellation)).Should().Be(1);
    });

    [Test]
    public Task Delete_on_a_folder_asks_first_then_moves_what_it_holds_up_a_level_with_nothing_on_the_form_to_save() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var bibingkaId = await SaveProductAsync("Bibingka", holidayId);
        var state = await OpenedStateAsync(mamonId);
        string? question = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            question = interaction.Input;
            interaction.SetOutput(true);
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Folder(breadsId)).Single(i => i.Header == "Delete"));

        state.ErrorMessage.Should().BeNull();
        question.Should().Be("Delete the 'Breads' folder? Its 1 product and 1 folder move up to Products.");
        (await FolderOfAsync(mamonId)).Should().Be((int?)null);
        (await FolderOfAsync(bibingkaId)).Should().Be(holidayId);
        state.View.List.ProductTree.Folder(breadsId).Should().BeNull();
        TitlesIn(state.View.List.ProductTree.Top).Should().Equal("Holiday", "Mamon", "Deleted");
        state.SelectedProduct!.Id.Should().Be(mamonId);
        state.History.IsDirty.Should().BeFalse("the folder went in the database: there is nothing to save");
    });

    [Test]
    public Task Delete_on_a_product_asks_first_moves_it_to_Deleted_and_closes_its_tab_only_if_one_holds_it() => UiThread.RunAsync(async () =>
    {
        var mamonId = await SaveProductAsync("Mamon", null);
        var ensaymadaId = await SaveProductAsync("Ensaymada", null);
        var state = await OpenedStateAsync(mamonId);
        string? question = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            question = interaction.Input;
            interaction.SetOutput(true);
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(ensaymadaId)).Single(i => i.Header == "Delete"));

        question.Should().Be("Delete 'Ensaymada'? It can be restored from the Deleted folder.");
        state.Products.Select(p => p.Name).Should().Equal("Mamon");
        state.DeletedProducts.Select(p => p.Name).Should().Equal("Ensaymada");
        TitlesIn(state.View.List.ProductTree.DeletedFolder).Should().Equal("Ensaymada");
        state.SelectedProduct!.Id.Should().Be(mamonId, "the one showing was not the one deleted");
        state.View.Tabs.All.Should().ContainSingle("no tab held the one deleted");

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Delete"));

        state.View.Products.Should().BeEmpty();
        TitlesIn(state.View.List.ProductTree.DeletedFolder).Should().Equal("Ensaymada", "Mamon");
        state.View.IsBlank(state.View.Tabs.Active!).Should().BeTrue("the tab holding the one deleted closed, and a new one shows");
        state.View.Form!.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task A_deleted_products_row_leaves_the_form_as_it_is_and_its_menu_restores_it_or_deletes_it_permanently() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", null);
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(mamonId, Cancellation);
        var state = await OpenedStateAsync(pandesalId);
        var mamon = state.View.List.ProductTree.Find(mamonId)!;

        state.View.List.SelectedTreeNode = mamon;

        state.SelectedProduct!.Id.Should().Be(pandesalId, "a deleted product is not opened");
        state.View.List.SelectedTreeNode.Should().BeSameAs(mamon, "and its row stays picked");
        state.View.List.SelectedTreeProducts.Should().BeEmpty("no live product's menu takes it in");
        var menu = state.View.List.TreeMenuFor(mamon);
        Headers(menu).Should().Equal("Restore", "Delete Permanently");
        state.View.List.TreeShortcut("Del").Should().Match<TreeMenuItem>(i => i.Command == state.View.List.DeletePermanentlyCommand && i.Parameter == mamon);
        state.View.List.TreeShortcut("F2").Should().BeNull();
        state.View.List.TreeMenuFor(state.View.List.ProductTree.DeletedFolder).Should().BeEmpty("the folder itself has nothing to offer");
        state.ComponentsTable.ComponentProductOptions.Select(p => p.Id).Should().NotContain(mamonId);

        await RunAsync(menu.Single(i => i.Header == "Restore"));

        state.ErrorMessage.Should().BeNull();
        state.DeletedProducts.Should().BeEmpty();
        state.View.List.ProductTree.Folder(breadsId)!.Products.Should().ContainSingle(l => l.Product.Id == mamonId, "back where it was");
        state.View.List.ProductTree.Find(mamonId).Should().BeSameAs(mamon, "its row moves back with it");
        state.SelectedProduct!.Id.Should().Be(mamonId, "a restored product is opened");

        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(mamonId, Cancellation);
        await state.LoadCommand.ExecuteAsync();
        string? question = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            question = interaction.Input;
            interaction.SetOutput(true);
        });

        await RunAsync(state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Delete Permanently"));

        question.Should().StartWith("Delete 'Mamon' permanently?").And.EndWith("This cannot be undone.");
        state.DeletedProducts.Should().BeEmpty();
        state.View.List.ProductTree.Find(mamonId).Should().BeNull();
        (await new ProductRepository(CreateDbContextFactory()).GetByIdAsync(mamonId, Cancellation)).Should().BeNull();
    });

    [Test]
    public Task A_deleted_product_opened_from_elsewhere_is_picked_in_the_Deleted_folder_and_a_search_finds_it_there() => UiThread.RunAsync(async () =>
    {
        var mamonId = await SaveProductAsync("Mamon", null);
        var pandesalId = await SaveProductAsync("Pandesal", null);
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(mamonId, Cancellation);
        var state = await OpenedStateAsync(pandesalId);
        state.View.List.ProductTree.DeletedFolder.IsExpanded.Should().BeFalse();

        state.OpenRecord(mamonId);

        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.ProductTree.Find(mamonId));
        state.View.List.ProductTree.DeletedFolder.IsExpanded.Should().BeTrue("the row picked shows");
        state.SelectedProduct!.Id.Should().Be(pandesalId, "the form stays on what it showed");

        state.View.List.SearchText = "Pan";
        TitlesIn(state.View.List.ProductTree.DeletedFolder).Should().BeEmpty();
        state.View.List.SearchText = "Mam";
        TitlesIn(state.View.List.ProductTree.DeletedFolder).Should().Equal("Mamon");
    });

    [Test]
    public Task A_search_in_categories_shows_a_categorys_products_wherever_they_are_filed_and_follows_the_categories() => UiThread.RunAsync(async () =>
    {
        var breadsCategory = await AddProductCategoryAsync("Breads");
        var cakesCategory = await AddProductCategoryAsync("Cakes");
        var bakeryId = await AddFolderAsync("Bakery");
        var holidayId = await AddFolderAsync("Holiday", bakeryId);
        var trialsId = await AddFolderAsync("Trials");
        var pandesalId = await SaveProductAsync("Pandesal", bakeryId, breadsCategory);
        var bibingkaId = await SaveProductAsync("Bibingka", holidayId, cakesCategory);
        var testBunId = await SaveProductAsync("Test Bun", trialsId, categoryId: breadsCategory);
        await SaveProductAsync("Loose Loaf", null);
        var oldBunId = await SaveProductAsync("Old Bun", null, categoryId: breadsCategory);
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(oldBunId, Cancellation);
        var state = await LoadedStateAsync();
        var list = state.View.List;
        var tree = list.ProductTree;

        list.Filters.SearchBy.Should().Be(ProductSearchField.Products, "the search starts in the products' names");
        list.Filters.SearchBy = ProductSearchField.Categories;
        list.Filters.SearchPlaceholder.Should().Be("Search categories");
        list.SearchText = "BREAD";

        list.VisibleProducts.Select(p => p.Id).Should().BeEquivalentTo([pandesalId, testBunId], "a category's name holds it, in any case");
        TitlesIn(tree.Top).Should().Equal(["Bakery", "Trials", "Deleted"], "only the folders holding a match show");
        TitlesIn(tree.Folder(bakeryId)!).Should().Equal("Pandesal");
        TitlesIn(tree.Folder(trialsId)!).Should().Equal("Test Bun");
        TitlesIn(tree.DeletedFolder).Should().Equal(["Old Bun"], "the Deleted folder is searched too");
        tree.Folder(bakeryId)!.Count.Should().Be(1);

        // A product opened from elsewhere that the search hides shows: the search goes, and what it looks in stays.
        list.SearchText = "cake";
        state.OpenRecord(pandesalId);
        list.SearchText.Should().BeEmpty();
        list.Filters.SearchBy.Should().Be(ProductSearchField.Categories);
        tree.Folder(bakeryId)!.Count.Should().Be(2);

        // Renamed in Settings, a category is found by its new name as the list reads it again.
        list.SearchText = "tortes";
        list.VisibleProducts.Should().BeEmpty();
        await new ProductCategoryRepository(CreateDbContextFactory()).UpdateAsync(new ProductCategory { Id = cakesCategory, Name = "Cakes & Tortes" }, Cancellation);
        await state.LoadCommand.ExecuteAsync();
        list.VisibleProducts.Select(p => p.Id).Should().Equal(bibingkaId);

        // New Folder clears the search, so its row shows.
        await RunAsync(list.TreeMenuFor(null).Single(i => i.Header == "New Folder"));
        list.SearchText.Should().BeEmpty();
        tree.PendingFolder.Should().NotBeNull();
    });

    [Test]
    public Task F2_and_Del_do_what_the_menu_shows_for_the_one_row_picked() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var state = await LoadedStateAsync();
        var mamon = state.View.List.ProductTree.Find(mamonId)!;
        var breads = state.View.List.ProductTree.Folder(breadsId)!;

        state.View.List.SelectedTreeNode = mamon;
        state.View.List.TreeShortcut("F2").Should().Match<TreeMenuItem>(i => i.Command == state.View.List.RenameProductCommand && i.Parameter == mamon);
        state.View.List.TreeShortcut("Del").Should().Match<TreeMenuItem>(i => i.Command == state.View.List.DeleteProductsCommand);

        state.View.List.SelectedTreeNode = breads;
        state.View.List.TreeShortcut("F2")!.Command.Should().BeSameAs(state.View.List.RenameFolderCommand);
        state.View.List.TreeShortcut("Del")!.Command.Should().BeSameAs(state.View.List.DeleteFolderCommand);

        state.View.List.SelectedTreeNode = state.View.List.ProductTree.DeletedFolder;
        state.View.List.TreeShortcut("F2").Should().BeNull("Deleted cannot be renamed");
        state.View.List.TreeShortcut("Del").Should().BeNull("nor deleted");

        state.View.List.SelectedTreeNode = mamon;
        state.View.List.SelectedTreeNodes.Add(state.View.List.ProductTree.Find(pandesalId)!);
        state.View.List.TreeShortcut("Del")!.Header.Should().Be("Delete 2 Products");
        state.View.List.TreeShortcut("F2").Should().BeNull("one name is typed at a time");
        state.View.List.SelectedTreeNodes.Add(breads);
        state.View.List.TreeShortcut("Del").Should().BeNull("a folder's Delete asks about what it holds, so it is asked of one alone");
        state.View.List.SelectedTreeNodes.Remove(breads);
        state.View.List.SelectedTreeNodes.Add(state.View.List.ProductTree.DeletedFolder);
        state.View.List.TreeShortcut("Del").Should().BeNull("Deleted cannot be deleted");
    });

    [Test]
    public Task Folders_and_products_picked_together_move_together_and_one_Undo_puts_them_all_back() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var cakesId = await AddFolderAsync("Cakes");
        var pastriesId = await AddFolderAsync("Pastries");
        var mamonId = await SaveProductAsync("Mamon", cakesId);
        var bibingkaId = await SaveProductAsync("Bibingka", holidayId);
        var looseId = await SaveProductAsync("Ensaymada", null);
        var state = await LoadedStateAsync();
        var list = state.View.List;
        IListTreeScreen screen = list;
        var (holiday, cakes, pastries) = (list.ProductTree.Folder(holidayId)!, list.ProductTree.Folder(cakesId)!, list.ProductTree.Folder(pastriesId)!);
        object[] picked = [holiday, cakes, list.ProductTree.Find(mamonId)!, list.ProductTree.Find(looseId)!];
        list.SelectedTreeNode = picked[0];
        foreach (var row in picked.Skip(1))
        {
            list.SelectedTreeNodes.Add(row);
        }

        // A folder's menu, and a product's, cover them all.
        foreach (var on in new ProductTreeNode[] { holiday, list.ProductTree.Find(looseId)! })
        {
            Headers(list.TreeMenuFor(on)).Should().Equal("Move 4 Items to", "Cut 4 Items", "Paste");
        }

        Headers(list.TreeMenuFor(holiday)[0].Items).Should().Equal(["Products", "Breads", "Pastries"], "none goes in one of them");
        screen.CanDrop(picked, cakes).Should().BeFalse("Cakes cannot go in itself, so nothing goes there");

        // Mamon goes with Cakes, which it's in.
        (await DropAsync(state, [.. picked], pastries)).Should().BeSameAs(list.ProductTree.Find(looseId));

        state.ErrorMessage.Should().BeNull();
        list.MoveNotice.Should().Be("Moved 3 items to Pastries");
        pastries.Folders.Should().Equal(cakes, holiday);
        (await FolderOfAsync(looseId)).Should().Be(pastriesId);
        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
        (await FolderOfAsync(bibingkaId)).Should().Be(holidayId);
        list.SelectedTreeNodes.Should().BeEquivalentTo(picked, "the rows picked stay picked");

        await list.UndoMoveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        list.MoveNotice.Should().BeNull();
        holiday.ParentFolderId.Should().Be(breadsId);
        cakes.ParentFolderId.Should().BeNull();
        (await FolderOfAsync(looseId)).Should().BeNull();

        // Cut and pasted, the same.
        await RunAsync(list.TreeShortcut("Ctrl+X")!);
        list.CutNodes.Should().HaveCount(4);
        list.SelectedTreeNode = pastries;
        await RunAsync(list.TreeShortcut("Ctrl+V")!);
        pastries.Folders.Should().Equal(cakes, holiday);
        (await FolderOfAsync(looseId)).Should().Be(pastriesId);
    });

    [Test]
    public Task Rows_a_search_hides_are_picked_no_more_beside_others() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var list = state.View.List;
        var mamon = list.ProductTree.Find(mamonId)!;
        list.SelectedTreeNodes.Add(list.ProductTree.Find(pandesalId)!);
        list.SelectedTreeNodes.Add(list.ProductTree.Folder(cakesId)!);

        list.SearchText = "mamon";

        list.SelectedTreeNodes.Should().Equal(mamon);
        list.TreeShortcut("Del")!.Header.Should().Be("Delete", "only the one that shows");

        // A folder alone stays: the list is in it.
        list.SelectedTreeNode = list.ProductTree.Folder(cakesId);
        list.SearchText = "mam";
        list.SelectedTreeNode.Should().BeSameAs(list.ProductTree.Folder(cakesId));
    });

    [Test]
    public Task What_was_cut_is_pasted_though_a_search_hides_it() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var holidayId = await AddFolderAsync("Holiday", breadsId);
        var cakesId = await AddFolderAsync("Cakes");
        await SaveProductAsync("Mamon", cakesId);
        var bibingkaId = await SaveProductAsync("Bibingka", holidayId);
        var looseId = await SaveProductAsync("Ensaymada", null);
        var state = await LoadedStateAsync();
        var list = state.View.List;
        var tree = list.ProductTree;
        list.SelectedTreeNode = tree.Folder(breadsId);
        list.SelectedTreeNodes.Add(tree.Find(bibingkaId)!);
        list.SelectedTreeNodes.Add(tree.Find(looseId)!);
        await RunAsync(list.TreeShortcut("Ctrl+X")!);

        list.SearchText = "ensaymada";
        list.SearchText = "mamon";
        tree.Find(looseId).Should().BeNull();
        list.SearchText = string.Empty;
        list.IsCut(tree.Find(looseId)!).Should().BeTrue("its new row is faded too");
        list.SearchText = "mamon";
        list.SelectedTreeNode = tree.Folder(cakesId);
        await RunAsync(list.TreeShortcut("Ctrl+V")!);

        state.ErrorMessage.Should().BeNull();
        list.MoveNotice.Should().Be("Moved 2 items to Cakes");
        tree.Folder(breadsId)!.ParentFolderId.Should().Be(cakesId);
        (await FolderOfAsync(looseId)).Should().Be(cakesId);
        (await FolderOfAsync(bibingkaId)).Should().Be(holidayId, "it goes with Breads, whose folder Holiday the search hides");
    });

    [Test]
    public Task A_pick_called_off_puts_the_list_back_where_the_new_product_was_started() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", cakesId);
        var state = await LoadedStateAsync();
        var view = state.View;
        var list = view.List;
        view.OpensInPlace = true;
        var asked = 0;
        state.ConfirmUnsavedChanges.RegisterHandler(question =>
        {
            asked++;
            question.SetOutput(UnsavedChangesAnswer.Cancel);
        });
        list.SelectedTreeNode = list.ProductTree.Folder(breadsId);
        TypeName(view.Form!, "Pan de Coco");

        list.SelectedTreeNode = list.ProductTree.Find(mamonId);
        await Settle.UntilAsync(state, () => asked == 1 && list.SelectedTreeNode is null);

        view.Form!.NewProductTag.Should().Be("Goes in Breads");
        list.CurrentFolder.FolderId.Should().Be(breadsId);
    });

    [Test]
    public Task Opening_the_product_showing_takes_the_list_back_to_it() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var list = state.View.List;
        list.SelectedTreeNode = list.ProductTree.Folder(cakesId);

        state.View.OpenRecord(mamonId);

        list.SelectedTreeNode.Should().BeSameAs(list.ProductTree.Find(mamonId));
        list.CurrentFolder.FolderId.Should().Be(breadsId);
    });

    [Test]
    public Task Delete_says_which_product_out_of_sight_has_changes_not_saved() => UiThread.RunAsync(async () =>
    {
        var mamonId = await SaveProductAsync("Mamon", null);
        var pandesalId = await SaveProductAsync("Pandesal", null);
        var state = await OpenedStateAsync(mamonId);
        var view = state.View;
        var list = view.List;
        TypeDescription(view.Form!, "Toasted");
        view.OpenRecord(pandesalId);
        await Settle.UntilAsync(state, () => view.Form!.SelectedProduct?.Id == pandesalId);
        view.Tabs.All.Should().HaveCount(2);
        string? asked = null;
        view.ConfirmDelete.RegisterHandler(question =>
        {
            asked = question.Input;
            question.SetOutput(false);
        });
        list.SelectedTreeNodes.Add(list.ProductTree.Find(mamonId)!);

        await RunAsync(list.TreeShortcut("Del")!);

        asked.Should().Be("Delete 2 products? They can be restored from the Deleted folder. Unsaved changes in another tab will be lost: Mamon.");
    });

    [Test]
    public Task A_move_refused_for_one_of_them_moves_none() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var breadsHolidayId = await AddFolderAsync("Holiday", breadsId);
        var cakesHolidayId = await AddFolderAsync("Holiday", cakesId);
        var mamonId = await SaveProductAsync("Mamon", cakesId);
        var state = await LoadedStateAsync();
        var tree = state.View.List.ProductTree;

        await DropAsync(state, [tree.Find(mamonId)!, tree.Folder(breadsHolidayId)!, tree.Folder(cakesHolidayId)!], tree.Top);

        state.ErrorMessage.Should().Contain("Holiday", "two folders of one name cannot be side by side");
        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
        await state.LoadCommand.ExecuteAsync();
        tree.Folder(breadsHolidayId)!.ParentFolderId.Should().Be(breadsId);
        state.View.List.MoveNotice.Should().BeNull();
    });

    [Test]
    public Task Delete_on_several_products_asks_once_and_deletes_them_all() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var keptId = await SaveProductAsync("Ensaymada", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var list = state.View.List;
        List<string> asked = [];
        var answer = false;
        state.ConfirmDelete.RegisterHandler(question =>
        {
            asked.Add(question.Input);
            question.SetOutput(answer);
        });
        list.SelectedTreeNodes.Add(list.ProductTree.Find(pandesalId)!);

        await RunAsync(list.TreeShortcut("Del")!);
        state.Products.Should().HaveCount(3, "No deletes nothing");

        answer = true;
        await RunAsync(list.TreeShortcut("Del")!);

        state.ErrorMessage.Should().BeNull();
        asked.Should().Equal(Enumerable.Repeat("Delete 2 products? They can be restored from the Deleted folder.", 2));
        state.Products.Select(p => p.Id).Should().Equal(keptId);
        list.ProductTree.DeletedFolder.Products.Select(p => p.Title).Should().Equal("Mamon", "Pandesal");
        state.View.Form!.SelectedProduct.Should().BeNull("the one showing is gone");
        list.CurrentFolder.FolderId.Should().Be(breadsId, "the list stays where it was");
    });

    [Test]
    public Task A_product_opened_from_elsewhere_is_picked_alone_in_the_list() => UiThread.RunAsync(async () =>
    {
        var mamonId = await SaveProductAsync("Mamon", null);
        var pandesalId = await SaveProductAsync("Pandesal", null);
        var ensaymadaId = await SaveProductAsync("Ensaymada", null);
        var state = await OpenedStateAsync(mamonId);
        state.View.List.SelectedTreeNodes.Add(state.View.List.ProductTree.Find(pandesalId)!);

        state.OpenRecord(ensaymadaId);

        state.View.List.SelectedTreeNodes.Should().Equal(state.View.List.ProductTree.Find(ensaymadaId)!);
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.ProductTree.Find(ensaymadaId));
    });

    [Test]
    public Task Undoing_a_move_back_into_a_folder_deleted_since_is_refused_and_says_why() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await LoadedStateAsync();
        var moveTo = state.View.List.TreeMenuFor(state.View.List.ProductTree.Find(mamonId)).Single(i => i.Header == "Move to");
        await RunAsync(moveTo.Items.Single(i => i.Header == "Cakes"));
        await new ProductFolderRepository(CreateDbContextFactory()).DeleteAsync(breadsId, Cancellation);

        await state.View.List.UndoMoveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("The folder to move it to no longer exists.");
        (await FolderOfAsync(mamonId)).Should().Be(cakesId);
    });

    [Test]
    public Task The_folders_left_closed_stay_closed_next_time_and_a_new_folder_opens() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var store = new InMemoryViewStateStore();
        (await LoadedStateAsync(store)).View.Dispose();
        store.WriteCount.Should().Be(0, "nothing opened or closed is nothing to remember");
        var first = await LoadedStateAsync(store);

        first.View.List.ProductTree.Folder(breadsId)!.IsExpanded = false;

        await Settle.EventuallyAsync(
            () => store.ReadList(ProductsList.ClosedFoldersKey)?.Contains($"Folder/{breadsId}") == true,
            () => string.Join(", ", store.ReadList(ProductsList.ClosedFoldersKey) ?? []));
        first.View.Dispose();

        var pastriesId = await AddFolderAsync("Pastries");
        var next = await LoadedStateAsync(store);
        next.View.List.ProductTree.Folder(breadsId)!.IsExpanded.Should().BeFalse();
        next.View.List.ProductTree.Folder(cakesId)!.IsExpanded.Should().BeTrue();
        next.View.List.ProductTree.Folder(pastriesId)!.IsExpanded.Should().BeTrue("a folder new since opens, as every folder first did");

        // One closed just before the app closes is written as it closes.
        next.View.List.ProductTree.Folder(cakesId)!.IsExpanded = false;
        next.View.Dispose();
        store.ReadList(ProductsList.ClosedFoldersKey).Should().Contain($"Folder/{cakesId}");
    });

    [Test]
    public Task The_folders_the_list_kept_open_before_open_again_and_the_rest_start_closed() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var cakesId = await AddFolderAsync("Cakes");
        var store = new InMemoryViewStateStore();
        store.WriteList(ProductsList.OpenFoldersKey, ["Production", $"Folder/{breadsId}"]);

        var state = await LoadedStateAsync(store);

        state.View.List.ProductTree.Folder(breadsId)!.IsExpanded.Should().BeTrue();
        state.View.List.ProductTree.Folder(cakesId)!.IsExpanded.Should().BeFalse();

        // Kept as closed folders from then on.
        state.View.Dispose();
        store.ReadList(ProductsList.ClosedFoldersKey).Should().Contain($"Folder/{cakesId}").And.NotContain($"Folder/{breadsId}");
    });

    private static IEnumerable<string> Headers(IEnumerable<TreeMenuItem> menu) => menu.Where(i => !i.IsSeparator).Select(i => i.Header);

    private static IEnumerable<string> TitlesIn(ProductFolderNode folder) => folder.Children.Select(c => c.Title);

    [Test]
    public Task A_product_whose_current_price_earns_less_than_its_target_markup_is_flagged_in_the_list() => UiThread.RunAsync(async () =>
    {
        var fillingId = await AddRoleAsync("Filling");
        var ubeId = await AddIngredientAsync("Ube", costPerGram: 0.25m);
        var (shortId, _) = await AddProductWithSubRecipeAsync("Ube Pandesal", fillingId, [(ubeId, 100m)], weightPerPiece: 10m);
        var (enoughId, _) = await AddProductWithSubRecipeAsync("Ube Roll", fillingId, [(ubeId, 100m)], weightPerPiece: 10m);

        // 2.50 of ube a piece and a 30% target: 3.00 earns well under it, 10.00 well over, whatever the VAT.
        await PriceAsync(shortId, currentPrice: 3m, targetMarkupPercent: 30m);
        await PriceAsync(enoughId, currentPrice: 10m, targetMarkupPercent: 30m);

        var state = await LoadedStateAsync();
        await Settle.UntilAsync(state, () => state.View.List.ProductTree.Find(shortId)!.IsBelowTargetMarkup, () => "not flagged yet");

        state.View.List.ProductTree.Find(enoughId)!.IsBelowTargetMarkup.Should().BeFalse();
    });

    [Test]
    public Task A_product_with_a_section_that_has_no_piece_size_is_flagged_in_the_list() => UiThread.RunAsync(async () =>
    {
        var fillingId = await AddRoleAsync("Filling");
        var ubeId = await AddIngredientAsync("Ube", costPerGram: 0.25m);

        // Ube Pandesal's filling has neither a weight per piece nor a yield yet, so it costs the bread nothing.
        var (unsizedId, _) = await AddProductWithSubRecipeAsync("Ube Pandesal", fillingId, [(ubeId, 100m)], weightPerPiece: 0m);
        var (sizedId, _) = await AddProductWithSubRecipeAsync("Ube Roll", fillingId, [(ubeId, 100m)], weightPerPiece: 10m);

        var state = await LoadedStateAsync();
        await Settle.UntilAsync(state, () => state.View.List.ProductTree.Find(unsizedId)!.HasSectionWithoutPieceSize, () => "not flagged yet");

        state.View.List.ProductTree.Find(sizedId)!.HasSectionWithoutPieceSize.Should().BeFalse();
    });

    private async Task PriceAsync(int productId, decimal currentPrice, decimal targetMarkupPercent)
    {
        await using var dbContext = CreateDbContext();
        var product = await dbContext.Products.SingleAsync(p => p.Id == productId, Cancellation);
        product.CurrentPrice = currentPrice;
        if (await dbContext.CostingParameters.SingleOrDefaultAsync(c => c.ProductId == productId, Cancellation) is { } costing)
        {
            costing.MarkupPercent = targetMarkupPercent;
        }
        else
        {
            dbContext.CostingParameters.Add(new CostingParameters { ProductId = productId, MarkupPercent = targetMarkupPercent });
        }

        await dbContext.SaveChangesAsync(Cancellation);
    }

    [Test]
    public Task Picking_another_product_over_unsaved_changes_opens_it_in_a_tab_of_its_own_and_asks_nothing() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.Cancel);
        state.EditingName = "Mamon Tostado";

        Click(state, state.View.List.ProductTree.Find(pandesalId)!);
        var pandesal = state.View.Form!;
        await Settle.UntilAsync(pandesal, () => pandesal.SelectedProduct?.Id == pandesalId && pandesal.AreDetailsReady, () => $"selected={pandesal.SelectedProduct?.Id}");

        asked.Should().BeEmpty("the changes stay in their own tab: nothing is left");
        pandesal.Should().NotBeSameAs(state);
        pandesal.EditingName.Should().Be("Pandesal");
        state.SelectedProduct!.Id.Should().Be(mamonId);
        state.EditingName.Should().Be("Mamon Tostado");
        state.History.IsDirty.Should().BeTrue();
        state.View.Tabs.All.Select(tab => tab.Form).Should().Equal(state, pandesal);
        state.View.List.SelectedTreeNode.Should().BeSameAs(state.View.List.ProductTree.Find(pandesalId), "the list follows the tab showing");
    });

    [Test]
    public Task A_pick_takes_the_form_showing_once_its_changes_may_go_and_one_open_in_another_tab_shows_there() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var ensaymadaId = await SaveProductAsync("Ensaymada", breadsId);
        var state = await LoadedStateAsync();
        var view = state.View;
        view.OpensInPlace = true;
        var answer = UnsavedChangesAnswer.Cancel;
        state.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(answer));

        Click(state, view.List.ProductTree.Find(mamonId)!);
        await Settle.UntilAsync(state, () => state.SelectedProduct?.Id == mamonId && state.AreDetailsReady);
        state.EditingName = "Typed";
        Click(state, view.List.ProductTree.Find(pandesalId)!);
        await Settle.UntilAsync(state, () => view.List.SelectedTreeNode == view.List.ProductTree.Find(mamonId));
        (view.Tabs.All.Count, state.SelectedProduct?.Id, state.EditingName).Should().Be((1, mamonId, "Typed"), "Cancel stays");

        answer = UnsavedChangesAnswer.DontSave;
        Click(state, view.List.ProductTree.Find(pandesalId)!);
        await Settle.UntilAsync(state, () => state.SelectedProduct?.Id == pandesalId && state.AreDetailsReady);
        (view.Tabs.All.Count, view.Form).Should().Be((1, state));

        // The window's +, and a pick there.
        var other = view.ShowBlank(_ => true).Form;
        Click(state, view.List.ProductTree.Find(ensaymadaId)!);
        await Settle.UntilAsync(other, () => other.SelectedProduct?.Id == ensaymadaId && other.AreDetailsReady);
        Click(state, view.List.ProductTree.Find(pandesalId)!);
        view.Form.Should().BeSameAs(state);
        (view.Tabs.All.Count, other.EditingName).Should().Be((2, "Ensaymada"));
    });

    [Test]
    [Arguments(UnsavedChangesAnswer.Save, "Mamon Tostado", true)]
    [Arguments(UnsavedChangesAnswer.DontSave, "Mamon", true)]
    [Arguments(UnsavedChangesAnswer.Cancel, "Mamon", false)]
    public Task Closing_a_tab_with_changes_asks_about_them_first(UnsavedChangesAnswer answer, string savedName, bool closes) => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var pandesalId = await SaveProductAsync("Pandesal", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var view = state.View;
        var asked = AnswerUnsavedChanges(state, answer);
        state.EditingName = "Mamon Tostado";
        Click(state, view.List.ProductTree.Find(pandesalId)!);
        var mamonTab = view.Tabs.Holding(mamonId)!;

        (await view.CloseTabAsync(mamonTab)).Should().Be(closes);

        asked.Should().ContainSingle().Which.Should().StartWith("Save changes to Mamon Tostado?");
        view.Tabs.All.Contains(mamonTab).Should().Be(!closes);
        (await NameOfAsync(mamonId)).Should().Be(savedName);
        if (!closes)
        {
            view.Tabs.Active.Should().BeSameAs(mamonTab, "it is shown, so the question is about the form in view");
            state.EditingName.Should().Be("Mamon Tostado");
        }
    });

    [Test]
    public Task New_over_unsaved_changes_opens_a_new_tab_and_keeps_them() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.Cancel);
        state.EditingName = "Mamon Tostado";

        await state.NewCommand.ExecuteAsync();

        asked.Should().BeEmpty();
        var fresh = state.View.Form!;
        fresh.Should().NotBeSameAs(state);
        fresh.EditingId.Should().Be(0);
        state.SelectedProduct!.Id.Should().Be(mamonId);
        state.EditingName.Should().Be("Mamon Tostado");
        state.View.List.ProductTree.PendingProduct.Should().NotBeNull("the new product's row is added for its name");
    });

    [Test]
    public Task Clone_over_unsaved_changes_asks_first_and_Cancel_makes_nothing() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.Cancel);
        state.EditingName = "Mamon Tostado";
        state.EditingCloneName = "Mamon Ube";

        await state.CloneCommand.ExecuteAsync();

        asked.Should().ContainSingle();
        state.Products.Should().NotContain(p => p.Name == "Mamon Ube");
        state.SelectedProduct!.Id.Should().Be(mamonId);
        state.EditingName.Should().Be("Mamon Tostado");
    });

    [Test]
    public Task Leaving_the_screen_without_saving_puts_the_form_back_as_it_was_saved() => UiThread.RunAsync(async () =>
    {
        var breadsId = await AddFolderAsync("Breads");
        var mamonId = await SaveProductAsync("Mamon", breadsId);
        var state = await OpenedStateAsync(mamonId);
        AnswerUnsavedChanges(state, UnsavedChangesAnswer.DontSave);
        state.EditingName = "Mamon Tostado";

        (await state.ResolveUnsavedChangesAsync(revert: true)).Should().BeTrue();

        await Settle.UntilAsync(state,
            () => state.EditingName == "Mamon" && state.AreDetailsReady && !state.History.IsDirty,
            () => $"name={state.EditingName}");
        state.SelectedProduct!.Id.Should().Be(mamonId);
        (await NameOfAsync(mamonId)).Should().Be("Mamon");
    });

    // No puts a new product back blank. What's typed into it next has to count, or it's lost with no question asked.
    [Test]
    public Task What_is_typed_after_no_on_a_new_product_counts_as_unsaved() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();
        var asked = AnswerUnsavedChanges(state, UnsavedChangesAnswer.DontSave);
        state.EditingName = "Mamon";
        (await state.ResolveUnsavedChangesAsync(revert: true)).Should().BeTrue();
        state.EditingName.Should().BeEmpty();
        state.History.IsDirty.Should().BeFalse();
        state.History.CanUndo.Should().BeFalse("what was discarded is not there to undo back to");

        state.EditingName = "Mamon Tostado";

        state.History.IsDirty.Should().BeTrue();
        await state.ResolveUnsavedChangesAsync(revert: false);
        asked.Should().HaveCount(2);
    });

    /// <summary>Answers the question about unsaved changes with <paramref name="answer"/>, collecting each question asked.</summary>
    private static List<string> AnswerUnsavedChanges(ProductForm state, UnsavedChangesAnswer answer)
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
    private static void Click(ProductForm state, object row)
    {
        state.View.List.SelectedTreeNodes.Clear();
        state.View.List.SelectedTreeNodes.Add(row);
    }

    private async Task<string> NameOfAsync(int productId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Products.Where(p => p.Id == productId).Select(p => p.Name).SingleAsync(Cancellation);
    }

    /// <summary>Drops <paramref name="nodes"/> on <paramref name="target"/> as the list does, then waits for the moves to be offered again.</summary>
    private static async Task<object?> DropAsync(ProductForm state, IEnumerable<object> nodes, object? target)
    {
        var shown = await ((IListTreeScreen)state.View.List).DropAsync(nodes, target);
        await MovesOfferedAgainAsync(state);
        return shown;
    }

    /// <summary>
    /// The moves are offered again once a move or its Undo is done, before a drop or a paste: a command's run is over as
    /// its ExecuteAsync ends.
    /// </summary>
    private static Task MovesOfferedAgainAsync(ProductForm state)
    {
        ((System.Windows.Input.ICommand)state.View.List.MoveCommand).CanExecute(null).Should().BeTrue("the move is done");
        return Task.CompletedTask;
    }

    /// <summary>Runs the item's command with its parameter, as the menu does when it's clicked, and waits for it to finish.</summary>
    private static async Task RunAsync(TreeMenuItem item)
    {
        switch (item.Command)
        {
            case ScreenCommand<ProductListMove> move:
                await move.ExecuteAsync((ProductListMove)item.Parameter!);
                break;
            case ScreenCommand<IReadOnlyList<ProductTreeNode>> onRows:
                await onRows.ExecuteAsync((IReadOnlyList<ProductTreeNode>)item.Parameter!);
                break;
            case ScreenCommand<ProductTreeNode> onRow:
                await onRow.ExecuteAsync((ProductTreeNode)item.Parameter!);
                break;
            case ScreenCommand plain:
                await plain.ExecuteAsync();
                break;
            case ScreenCommand<IReadOnlyList<Product>> onProducts:
                await onProducts.ExecuteAsync((IReadOnlyList<Product>)item.Parameter!);
                break;
            case ScreenCommand<ProductLeafNode> onProduct:
                await onProduct.ExecuteAsync((ProductLeafNode)item.Parameter!);
                break;
            case ScreenCommand<ProductFolderNode?> onFolder:
                await onFolder.ExecuteAsync((ProductFolderNode?)item.Parameter);
                break;
            default:
                throw new InvalidOperationException($"'{item.Header}' runs nothing a test knows how to wait for.");
        }
    }

    /// <summary>A name typed into the header and left, as one undo step, the way the name box records it.</summary>
    private static void TypeName(ProductForm state, string name)
    {
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        state.EditingName = name;
        recorder.EndUndoStep();
    }

    private static void TypeDescription(ProductForm state, string description)
    {
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        state.EditingDescription = description;
        recorder.EndUndoStep();
    }

    private async Task<int> AddProductCategoryAsync(string name)
    {
        await using var dbContext = CreateDbContext();
        var category = new ProductCategory { Name = name };
        dbContext.ProductCategories.Add(category);
        await dbContext.SaveChangesAsync(Cancellation);
        return category.Id;
    }

    /// <summary>A folder of the list, inside <paramref name="parentId"/> or at the top.</summary>
    private async Task<int> AddFolderAsync(string name, int? parentId = null)
    {
        var folder = new ProductFolder { Name = name, ParentId = parentId };
        await new ProductFolderRepository(CreateDbContextFactory()).AddAsync(folder, Cancellation);
        return folder.Id;
    }

    private async Task<ProductFolder> SingleFolderAsync(string name)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ProductFolders.SingleAsync(f => f.Name == name, Cancellation);
    }

    /// <summary>A product with nothing but its name, folder and category, saved as the Products screen saves a new one.</summary>
    private Task<int> SaveProductAsync(string name, int? folderId, int? categoryId = null) =>
        new ProductRepository(CreateDbContextFactory()).SaveAsync(
            new Product { Name = name, FolderId = folderId, CategoryId = categoryId }, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);

    private async Task<int?> FolderOfAsync(int productId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Products.Where(p => p.Id == productId).Select(p => p.FolderId).SingleAsync(Cancellation);
    }

    private async Task<Product> ProductNamedAsync(string name)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Products.SingleAsync(p => p.Name == name, Cancellation);
    }

    private async Task<ProductForm> LoadedStateAsync(IViewStateStore? viewStateStore = null)
    {
        var state = CreateState(viewStateStore);
        await state.LoadCommand.ExecuteAsync();
        return state;
    }

    /// <summary>The screen with <paramref name="productId"/> open on the form, its details in.</summary>
    private async Task<ProductForm> OpenedStateAsync(int productId)
    {
        var state = await LoadedStateAsync();
        state.OpenRecord(productId);
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.SelectedProduct?.Id == productId, () => $"ready={state.AreDetailsReady}");
        return state;
    }

    private ProductForm CreateState(IViewStateStore? viewStateStore)
    {
        var factory = CreateDbContextFactory();
        return ProductsViews.Create(factory, CreateUnitOfWork(), viewStateStore).Form!;
    }
}
