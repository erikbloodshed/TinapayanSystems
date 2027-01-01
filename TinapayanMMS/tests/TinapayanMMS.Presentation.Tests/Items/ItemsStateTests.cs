using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Items;

/// <summary>The Items view (ItemsState, ItemsList, ItemForm), over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_new_item_is_named_in_the_list_and_saved_in_its_category() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar");
        using var view = await LoadedAsync(services);
        var flour = view.Categories.Single(c => c.Name == "Flour");
        await view.List.MoveItemsCommand.ExecuteAsync([new ItemMove(sugar, flour.Id)]);

        // New Item from a row of the category takes it: its row is named in place, in the table.
        await view.List.NewItemInCommand.ExecuteAsync(view.List.Table.Find(sugar));
        await view.List.CommitTreeNameAsync("Bread Flour");
        var form = view.Form!;
        await form.WhenIdleAsync();
        form.StandardUnit = Unit(view, "kg");
        (form.PurchasingUnit, form.PurchasingFactor) = (Unit(view, "sk"), 25m);
        form.PurchasingText.Should().Be("sk (= 25 kg)");
        form.HasUnsavedChanges.Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.SelectedItem!.Name, form.HasUnsavedChanges, form.TabTitle).Should().Be(("Bread Flour", false, "Bread Flour"));
        view.List.Table.PendingItem.Should().BeNull("the saved item has a row of its own");
        view.List.Table.Rows.Select(r => (r.Item.Name, r.Item.CategoryName)).Should().Equal(("Bread Flour", "Flour"), ("Sugar", "Flour"));
    });

    [Test]
    public Task A_category_typed_that_isnt_one_is_offered_and_added() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        var asked = new List<string>();
        form.PromptForNewCategory.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(q.Input);
        });

        // As the window drives it: the picker takes the cursor, a name it doesn't list is typed, Tab answers no pick, it's left.
        form.CategoryPicker.Begin();
        form.CategorySearchText = "Dairy";
        form.CategoryPicker.Pick(null);
        await form.CategoryPicker.CommitAsync();
        await form.WhenIdleAsync();

        asked.Should().Equal("Dairy");
        (form.Category?.Name, form.SuccessMessage, form.ErrorMessage).Should().Be(("Dairy", "Dairy was added.", null));
        view.Categories.Select(c => c.Name).Should().Equal(["Dairy", "Flour"]);

        // A listed name, whatever its case, is picked without asking; an undo takes the pick back.
        form.CategoryPicker.Begin();
        form.CategorySearchText = " flour ";
        form.CategoryPicker.Pick(null);
        await form.CategoryPicker.CommitAsync();
        form.Category!.Name.Should().Be("Flour");
        asked.Should().ContainSingle();
        form.TryUndo();
        form.Category!.Name.Should().Be("Dairy");
    });

    [Test]
    public Task An_item_picked_opens_in_the_preview_tab_and_one_with_changes_keeps_its_own() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var (sugar, salt) = (await SaveAsync(services, "Sugar"), await SaveAsync(services, "Salt"));
        using var view = await LoadedAsync(services);

        await OpenAsync(view, sugar);
        view.Form!.Remarks = "Keep dry";
        await OpenAsync(view, salt);

        view.Tabs.All.Select(t => (t.Form.TabTitle, t.IsPreview)).Should().Equal(("Sugar", false), ("Salt", true));
        view.Tabs.Holding(sugar)!.Form.Remarks.Should().Be("Keep dry");
        await OpenAsync(view, sugar);
        view.Tabs.All.Should().HaveCount(2, "a record shows in one tab at most");
    });

    [Test]
    public Task Picking_a_row_in_the_table_opens_its_item_without_touching_the_selection_mid_change() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var (sugar, salt) = (await SaveAsync(services, "Sugar"), await SaveAsync(services, "Salt"));
        using var view = await LoadedAsync(services);

        // The table listens to the rows picked too: with two listeners, the collection refuses a change made while it changes.
        view.List.SelectedTreeNodes.CollectionChanged += (_, _) => { };
        foreach (var id in new[] { sugar, salt })
        {
            view.List.SelectedTreeNodes.Clear();
            view.List.SelectedTreeNodes.Add(view.List.Table.Find(id)!);
            await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
        }

        (view.ErrorMessage, view.Form!.ErrorMessage).Should().Be(((string?)null, (string?)null));
        view.Form.Name.Should().Be("Salt");
        view.List.SelectedTreeNode.Should().BeSameAs(view.List.Table.Find(salt));
    });

    [Test]
    public Task An_undo_takes_a_field_back_and_a_redo_puts_it_again() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;

        Step(form, () => form.ReorderPoint = 20m);
        Step(form, () => form.Description = "White");
        form.TryUndo().Should().BeTrue();
        (form.ReorderPoint, form.Description, form.HasUnsavedChanges).Should().Be(((decimal?)20m, "", true));
        form.TryUndo().Should().BeTrue();
        form.HasUnsavedChanges.Should().BeFalse("undone back to how it was loaded");
        form.TryRedo().Should().BeTrue();
        form.ReorderPoint.Should().Be(20m);
    });

    [Test]
    public Task Move_To_in_a_rows_menu_files_the_item_at_once_and_undo_takes_it_back() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        view.Form!.Remarks = "Typed";
        var row = view.List.Table.Find(sugar)!;
        var moveTo = view.List.TreeMenuFor(row).Single(m => m.Header == "Move to");

        var flour = moveTo.Items.Single(m => m.Header == "Flour");
        flour.Command.Should().BeSameAs(view.List.MoveItemsCommand);
        await view.List.MoveItemsCommand.ExecuteAsync((IReadOnlyList<ItemMove>)flour.Parameter!);

        view.ErrorMessage.Should().BeNull();
        view.Form.ErrorMessage.Should().BeNull();
        row.Item.CategoryName.Should().Be("Flour", "the row shows the category it was filed in");
        (view.Form.Category?.Name, view.Form.Remarks).Should().Be(("Flour", "Typed"));
        view.List.MoveNotice.Should().Be("Moved Sugar to Flour");
        await view.List.UndoMoveCommand.ExecuteAsync();
        view.List.Table.Find(sugar)!.Item.CategoryName.Should().BeNull();
        view.Form.Category.Should().BeNull();
    });

    [Test]
    public Task A_columns_header_puts_the_table_in_its_order_and_turns_it_about() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar");
        await SaveAsync(services, "Salt");
        var flour = (await UseCase<ICategoryEditor>(services).GetAllAsync(Cancellation)).Single(c => c.Name == "Flour");
        using var view = await LoadedAsync(services);
        await view.List.MoveItemsCommand.ExecuteAsync([new ItemMove(sugar, flour.Id)]);

        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal("Salt", "Sugar");

        await view.List.SortByCommand.ExecuteAsync(ItemsColumn.Name);
        (view.List.SortedBy, view.List.IsReversed).Should().Be((ItemsColumn.Name, true), "the column it was in order of already is turned about");
        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal("Sugar", "Salt");

        await view.List.SortByCommand.ExecuteAsync(ItemsColumn.Category);
        (view.List.SortedBy, view.List.IsReversed).Should().Be((ItemsColumn.Category, false));
        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal(["Sugar", "Salt"], "a category comes before none at all");

        // Only the column picked is turned about: an item in no category stays last, and the names within stay A to Z.
        await view.List.SortByCommand.ExecuteAsync(ItemsColumn.Category);
        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal(["Sugar", "Salt"], "no category is last either way about");

        await view.List.SortByCommand.ExecuteAsync(ItemsColumn.Stock);
        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal(["Salt", "Sugar"], "neither has stock, so their names tell them apart");
        await view.List.SortByCommand.ExecuteAsync(ItemsColumn.Stock);
        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal(["Salt", "Sugar"], "the most stock first leaves the names A to Z");
    });

    [Test]
    public Task Another_pcs_save_shows_in_a_form_with_nothing_typed_and_a_typed_one_keeps_its_text() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var (sugar, salt) = (await SaveAsync(services, "Sugar"), await SaveAsync(services, "Salt"));
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        view.Form!.Remarks = "Keep dry";
        await OpenAsync(view, salt);

        foreach (var id in new[] { sugar, salt })
        {
            var opened = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
            await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(opened with { Description = "Changed elsewhere" }, opened.UpdatedAt), Cancellation);
        }

        await view.LoadCommand.ExecuteAsync();
        await view.Form.WhenIdleAsync();

        view.Tabs.Holding(salt)!.Form.Description.Should().Be("Changed elsewhere");
        var typed = view.Tabs.Holding(sugar)!.Form;
        (typed.Description, typed.Remarks).Should().Be(("", "Keep dry"));
    });

    [Test]
    public Task Renaming_an_item_in_the_list_saves_it_and_the_form_takes_the_name() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);

        await view.List.RenameItemCommand.ExecuteAsync(view.List.Table.Find(sugar)!);
        await view.List.CommitTreeNameAsync("White Sugar");

        (view.Form!.Name, view.Form.HasUnsavedChanges).Should().Be(("White Sugar", false));
        (await UseCase<IItemQueries>(services).GetAsync(sugar, Cancellation)).Name.Should().Be("White Sugar");
    });

    [Test]
    public Task A_search_leaves_only_the_rows_it_matches() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        await SaveAsync(services, "Sugar");
        await SaveAsync(services, "Salt");
        using var view = await LoadedAsync(services);

        view.List.SearchText = "sal";

        view.List.Table.Rows.Select(r => r.Item.Name).Should().Equal("Salt");
    });

    [Test]
    public Task The_storage_table_posts_each_place_typed_and_reads_back_what_stock_has() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync(stock: true);
        await AsksForSublocationAsync(services, asks: true);
        var sugar = await SaveAsync(services, "Sugar");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;
        var warehouse = view.Choices.Locations.Single(l => l.Id == Location.WarehouseId);
        form.Storage.Should().BeEmpty("nothing of it is anywhere yet");
        (form.Movements.Count, form.Orders.Count).Should().Be((0, 0), "nothing has moved it or ordered it");

        Step(form, () =>
        {
            var row = form.NewStorageRow();
            (row.Location, row.Sublocation, row.Quantity) = (warehouse, "A1", 20m);
            form.Storage.Add(row);
        });
        form.HasUnsavedChanges.Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("Sugar is saved, and its storage posted as an adjustment.");
        (form.HasUnsavedChanges, form.ItemStock.Total).Should().Be((false, 20m));
        form.Storage.Select(r => (r.Location?.Name, r.Sublocation, r.Quantity)).Should().Equal(("Warehouse", "A1", (decimal?)20m));

        // Lowered, undone and done again, then saved; then the place taken off, which takes its stock with it.
        Step(form, () => form.Storage[0].Quantity = 15m);
        form.TryUndo().Should().BeTrue();
        form.HasUnsavedChanges.Should().BeFalse("the table is as it was read");
        form.TryRedo().Should().BeTrue();
        form.StorageChanges().Should().Equal(new StorageChange(Location.WarehouseId, "A1", 20m, 15m));
        await form.SaveCommand.ExecuteAsync();
        form.ItemStock.Total.Should().Be(15m);

        form.SelectedStorageRow = form.Storage[0];
        await form.RemoveStorageRowCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (form.ItemStock.Total, form.Storage.Count).Should().Be((0m, 0));
        form.Movements.Select(m => (m.Type, m.In, m.Out, m.Balance)).Should().Equal(
            [(StockMovementType.Adjustment, 20m, 0m, 20m), (StockMovementType.Adjustment, 0m, 5m, 15m), (StockMovementType.Adjustment, 0m, 15m, 0m)],
            "Movement History reads each save's adjustment, the balance after it");
    });

    [Test]
    public Task The_storage_table_reads_stock_again_after_a_revert_and_a_quantity_cleared_changes_nothing() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync(stock: true);
        var sugar = await SaveAsync(services, "Sugar");
        await StockAsync(services, sugar, 20m);
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;

        Step(form, () => form.Remarks = "Changed");
        await form.RevertCommand.ExecuteAsync();
        form.Storage.Select(r => r.Quantity).Should().Equal(20m);

        Step(form, () => form.Storage[0].Quantity = null);
        form.StorageChanges().Should().BeEmpty("a box left empty is not 0");
    });

    [Test]
    public Task The_storage_table_follows_stock_until_something_is_typed_in_it_undone_or_not() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync(stock: true);
        var sugar = await SaveAsync(services, "Sugar");
        await StockAsync(services, sugar, 20m);
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;
        var row = form.Storage.Single();

        // Another PC adds 5: the table takes it, in the same row, and there's nothing to save.
        await MoreAsync(services, sugar);
        await view.LoadCommand.ExecuteAsync();
        await form.WhenIdleAsync();
        (form.Storage.Single(), row.Quantity, form.HasUnsavedChanges).Should().Be((row, 25m, false));

        // Typed and undone, then 5 more: the redo still holds what was typed, over what it was typed over.
        Step(form, () => row.Quantity = 15m);
        form.TryUndo().Should().BeTrue();
        await MoreAsync(services, sugar);
        await view.LoadCommand.ExecuteAsync();
        await form.WhenIdleAsync();
        form.TryRedo().Should().BeTrue();
        form.StorageChanges().Should().Equal(new StorageChange(Location.WarehouseId, string.Empty, 25m, 15m));
    });

    [Test]
    public Task With_no_sublocation_column_rows_moved_leave_their_shelves_and_each_is_on_its_own_again_moved_back() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync(stock: true);
        await UseCase<ILocationEditor>(services).SaveAsync(new([new LocationDetail(0, "Chiller", true, []), new LocationDetail(0, "Freezer", true, [])], [], []), Cancellation);
        var sugar = await SaveAsync(services, "Sugar");
        await StockAsync(services, sugar, 20m, sublocation: "A1");
        await StockAsync(services, sugar, 5m, sublocation: "A2");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;
        LocationDetail At(string name) => view.Choices.Locations.Single(l => l.Name == name);
        form.ShowsSublocation.Should().BeFalse("it is off as a new business starts");
        var (first, second) = (form.Storage[0], form.Storage[1]);

        Step(form, () => first.Location = At("Chiller"));
        Step(form, () => second.Location = At("Freezer"));
        form.StorageChanges().Should().BeEquivalentTo(
        [
            new StorageChange(At("Chiller").Id, string.Empty, 0m, 20m), new StorageChange(At("Freezer").Id, string.Empty, 0m, 5m),
            new StorageChange(Location.WarehouseId, "A1", 20m, 0m), new StorageChange(Location.WarehouseId, "A2", 5m, 0m),
        ]);

        // Back at the warehouse it's on its own shelf, not the first one free there.
        Step(form, () => second.Location = At("Warehouse"));
        form.StorageSublocationOf(second).Should().Be("A2");
        Step(form, () => first.Location = At("Warehouse"));
        form.StorageChanges().Should().BeEmpty();
        form.HasUnsavedChanges.Should().BeFalse();

        Step(form, () => second.Quantity = 4m);
        form.StorageChanges().Should().Equal(new StorageChange(Location.WarehouseId, "A1", 20m, 20m), new StorageChange(Location.WarehouseId, "A2", 5m, 4m));
    });

    [Test]
    public Task With_no_sublocation_column_only_a_rows_own_place_keeps_its_shelf() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync(stock: true);
        await AsksForSublocationAsync(services, asks: true);
        await UseCase<ILocationEditor>(services).SaveAsync(new([new LocationDetail(0, "Chiller", true, [])], [], []), Cancellation);
        var sugar = await SaveAsync(services, "Sugar");
        await StockAsync(services, sugar, 5m);
        await StockAsync(services, sugar, 20m, sublocation: "B1");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;
        LocationDetail At(string name) => view.Choices.Locations.Single(l => l.Name == name);
        var (loose, shelved) = (form.Storage[0], form.Storage[1]);

        // Its shelf typed over and not saved as the column goes: it's still on the one it was read on.
        Step(form, () => shelved.Sublocation = "B2");
        await AsksForSublocationAsync(services, asks: false);
        await view.LoadCommand.ExecuteAsync();
        await form.WhenIdleAsync();
        form.StorageChanges().Should().BeEmpty();

        // A new row where some stock is on no shelf takes the item's own shelf, not that stock's place.
        Step(form, () => (form.DefaultLocation, form.DefaultSublocation) = (At("Warehouse"), "A1"));
        var added = form.NewStorageRow();
        Step(form, () =>
        {
            (added.Location, added.Quantity) = (At("Warehouse"), 10m);
            form.Storage.Add(added);
        });
        new[] { loose, shelved, added }.Select(form.StorageSublocationOf).Should().Equal(string.Empty, "B1", "A1");

        // Moved, a row takes none of its shelf along, and undone it's on its own again.
        Step(form, () => shelved.Location = At("Chiller"));
        form.StorageSublocationOf(shelved).Should().BeEmpty();
        form.TryUndo().Should().BeTrue();
        form.Storage.Select(form.StorageSublocationOf).Should().Equal(string.Empty, "B1", "A1");
    });

    [Test]
    public Task With_the_sublocation_column_turned_off_a_shelf_typed_is_not_used_and_the_default_location_takes_the_items_own() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync(stock: true);
        await AsksForSublocationAsync(services, asks: true);
        var sugar = await SaveAsync(services, "Sugar");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var form = view.Form!;
        var warehouse = view.Choices.Locations.Single(l => l.Id == Location.WarehouseId);
        Step(form, () =>
        {
            var (typed, shelfOnly) = (form.NewStorageRow(), form.NewStorageRow());
            (typed.Location, typed.Sublocation, typed.Quantity) = (warehouse, "Z9", 10m);
            shelfOnly.Sublocation = "Z9";
            form.Storage.Add(typed);
            form.Storage.Add(shelfOnly);
        });
        form.StorageChanges().Should().Equal(new StorageChange(Location.WarehouseId, "Z9", 0m, 10m), new StorageChange(0, "Z9", 0m, 0m));

        await AsksForSublocationAsync(services, asks: false);
        await view.LoadCommand.ExecuteAsync();
        await form.WhenIdleAsync();
        form.ShowsSublocation.Should().BeFalse("the open form takes the setting with the view's load");
        form.StorageChanges().Should().Equal([new StorageChange(Location.WarehouseId, string.Empty, 0m, 10m)], "a row with only a shelf nobody sees is empty");

        // At the item's own location, the shelf a delivery would go to.
        Step(form, () => (form.DefaultLocation, form.DefaultSublocation) = (warehouse, "A1"));
        form.StorageChanges().Should().Equal(new StorageChange(Location.WarehouseId, "A1", 0m, 10m));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        form.Storage.Select(r => (r.Location?.Name, r.Sublocation, r.Quantity)).Should().Equal(("Warehouse", "A1", (decimal?)10m));
    });

    [Test]
    public Task A_delivered_price_shows_on_an_item_being_typed_into_and_its_save_leaves_it() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var flour = await SaveAsync(services, "Flour");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, flour);
        var form = view.Form!;
        form.Suppliers.Should().BeEmpty();
        Step(form, () => form.Remarks = "For breads");

        // Another PC's delivery, which saves no item.
        await SeedSupplierPriceAsync(flour, view.Choices.Suppliers.Single().Id, 52.75m);
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();

        (form.Remarks, form.HasUnsavedChanges, form.SupplierPriceUnit).Should().Be(("For breads", true, "kg"));
        form.Suppliers.Should().Equal(new CatalogRow("Mills Co", 52.75m));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        form.Suppliers.Should().Equal(new CatalogRow("Mills Co", 52.75m));
    });

    [Test]
    public Task An_open_item_that_s_gone_keeps_no_other_tab_from_following() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var (sugar, salt) = (await SaveAsync(services, "Sugar"), await SaveAsync(services, "Salt"));
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        var gone = view.Form!;
        gone.Remarks = "Keep dry";
        await OpenAsync(view, salt);
        var open = view.Form!;

        // A backup from before Sugar was added put back on the office PC, and salt delivered since.
        await using (var db = CreateDbContext())
        {
            await db.Items.Where(i => i.Id == sugar).ExecuteDeleteAsync(Cancellation);
        }

        await SeedSupplierPriceAsync(salt, view.Choices.Suppliers.Single().Id, 18m);
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();

        (view.ErrorMessage, gone.ErrorMessage, gone.Remarks).Should().Be((null, null, "Keep dry"));
        open.Suppliers.Should().Equal(new CatalogRow("Mills Co", 18m));
    });

    private static Task AsksForSublocationAsync(ServiceProvider services, bool asks) =>
        UseCase<IStoresSettingsEditor>(services).SaveAsync(new StoresSettingsDetail(new ReceivingFields(asks), AllowsNegativeStock: false), Cancellation);

    // 5 more of the item at the warehouse, posted on another PC's Adjustments: the item isn't saved.
    private static Task<int> MoreAsync(ServiceProvider services, int itemId) => UseCase<IStockAdjustmentEditor>(services).PostAsync(
        new StockAdjustmentSaveRequest(new StockAdjustmentDetail(0, AdjustmentKind.Adjustment, null, AdjustmentStatus.Draft, new DateOnly(2026, 12, 9), null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(itemId, Location.WarehouseId, string.Empty, 0m, 5m, null)]), null),
        Cancellation);

    // The item's stock at the warehouse set through its Storage, before the screen opens.
    private static async Task StockAsync(ServiceProvider services, int itemId, decimal quantity, decimal onHand = 0m, string sublocation = "")
    {
        var item = await UseCase<IItemQueries>(services).GetAsync(itemId, Cancellation);
        await UseCase<IItemEditor>(services).SaveAsync(
            new ItemSaveRequest(item, item.UpdatedAt, Storage: [new StorageChange(Location.WarehouseId, sublocation, onHand, quantity)]), Cancellation);
    }

    private static void Step(ItemForm form, Action change)
    {
        IUndoRecorder recorder = form;
        recorder.BeginUndoStep();
        change();
        recorder.EndUndoStep();
    }

    private static UnitOfMeasureDetail Unit(ItemsState view, string abbreviation) => view.Choices.Units.Single(u => u.Abbreviation == abbreviation);

    private static async Task OpenAsync(ItemsState view, int id)
    {
        view.OpenRecord(id);
        await view.Form!.WhenIdleAsync();
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
    }

    private static async Task<ItemsState> LoadedAsync(ServiceProvider services)
    {
        var view = new ItemsState(
            UseCase<IItemQueries>(services), UseCase<IItemEditor>(services), new ItemLookupEditors(UseCase<ICategoryEditor>(services), UseCase<IUnitOfMeasureEditor>(services)),
            UseCase<IStockQueries>(services), new InMemoryViewStateStore(),
            new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private async Task<ServiceProvider> KeeperAsync(bool stock = false)
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.StockControl, edit: stock),
        ]));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await UseCase<ICategoryEditor>(services).SaveAsync(new([new CategoryDetail(0, "Flour")], [], []), Cancellation);
        await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        return services;
    }

    private static async Task<int> SaveAsync(ServiceProvider services, string name)
    {
        var kg = (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        return await UseCase<IItemEditor>(services).SaveAsync(
            new ItemSaveRequest(new(0, name, null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []), null),
            Cancellation);
    }
}
