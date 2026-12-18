using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Items;

/// <summary>The Items view (ItemsState, ItemsList, ItemForm), over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_new_item_is_named_in_the_list_and_saved_with_its_categorys_code() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        using var view = await LoadedAsync(services);
        var flour = view.List.ItemTree.Roots.OfType<ItemFolderNode>().Single(f => f.Title == "Flour");

        await view.List.NewItemInCommand.ExecuteAsync(flour);
        await view.List.CommitTreeNameAsync("Bread Flour");
        var form = view.Form!;
        await form.WhenIdleAsync();
        form.NextCode.Should().Be("FLR-0001");
        form.StandardUnit = Unit(view, "kg");
        (form.PurchasingUnit, form.PurchasingFactor) = (Unit(view, "sk"), 25m);
        form.PurchasingText.Should().Be("sk (= 25 kg)");
        form.HasUnsavedChanges.Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.SelectedItem!.Code, form.HasUnsavedChanges, form.TabTitle).Should().Be(("FLR-0001", false, "Bread Flour"));
        view.List.ItemTree.PendingItem.Should().BeNull("the saved item has a row of its own");
        flour.Items.Select(l => l.Item.Name).Should().Equal("Bread Flour");
    });

    [Test]
    public Task A_category_typed_that_isnt_one_is_offered_and_added_and_its_folder_shows() => UiThread.RunAsync(async () =>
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
        view.List.ItemTree.Roots.OfType<ItemFolderNode>().Select(f => f.Title).Should().Contain("Dairy");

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
        var (sugar, salt) = (await SaveAsync(services, "Sugar", "S1"), await SaveAsync(services, "Salt", "S2"));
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
    public Task Picking_a_row_in_the_tree_opens_its_item_without_touching_the_selection_mid_change() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var (sugar, salt) = (await SaveAsync(services, "Sugar", "S1"), await SaveAsync(services, "Salt", "S2"));
        using var view = await LoadedAsync(services);

        // The tree listens to the rows picked too: with two listeners, the collection refuses a change made while it changes.
        view.List.SelectedTreeNodes.CollectionChanged += (_, _) => { };
        foreach (var id in new[] { sugar, salt })
        {
            view.List.SelectedTreeNodes.Clear();
            view.List.SelectedTreeNodes.Add(view.List.ItemTree.Find(id)!);
            await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
        }

        (view.ErrorMessage, view.Form!.ErrorMessage).Should().Be(((string?)null, (string?)null));
        view.Form.Name.Should().Be("Salt");
        view.List.SelectedTreeNode.Should().BeSameAs(view.List.ItemTree.Find(salt));
    });

    [Test]
    public Task An_undo_takes_a_field_back_and_a_redo_puts_it_again() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar", "S1");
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
    public Task Dropping_an_item_on_a_folder_files_it_there_at_once_and_undo_takes_it_back() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var sugar = await SaveAsync(services, "Sugar", "S1");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);
        view.Form!.Remarks = "Typed";
        IListTreeScreen tree = view.List;
        var leaf = view.List.ItemTree.Find(sugar)!;
        var flour = view.List.ItemTree.Roots.OfType<ItemFolderNode>().Single(f => f.Title == "Flour");

        tree.CanDrop([leaf], flour).Should().BeTrue();
        await tree.DropAsync([leaf], flour);

        view.ErrorMessage.Should().BeNull();
        view.Form.ErrorMessage.Should().BeNull();
        flour.Items.Single().Item.Id.Should().Be(sugar);
        (view.Form.Category?.Name, view.Form.Remarks).Should().Be(("Flour", "Typed"));
        view.List.MoveNotice.Should().Be("Moved Sugar to Flour");
        await view.List.UndoMoveCommand.ExecuteAsync();
        view.List.ItemTree.NoCategory.Items.Single().Item.Id.Should().Be(sugar);
        view.Form.Category.Should().BeNull();
    });

    [Test]
    public Task Another_pcs_save_shows_in_a_form_with_nothing_typed_and_a_typed_one_keeps_its_text() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var (sugar, salt) = (await SaveAsync(services, "Sugar", "S1"), await SaveAsync(services, "Salt", "S2"));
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
        var sugar = await SaveAsync(services, "Sugar", "S1");
        using var view = await LoadedAsync(services);
        await OpenAsync(view, sugar);

        await view.List.RenameItemCommand.ExecuteAsync(view.List.ItemTree.Find(sugar)!);
        await view.List.CommitTreeNameAsync("White Sugar");

        (view.Form!.Name, view.Form.HasUnsavedChanges).Should().Be(("White Sugar", false));
        (await UseCase<IItemQueries>(services).GetAsync(sugar, Cancellation)).Name.Should().Be("White Sugar");
    });

    [Test]
    public Task A_search_shows_only_the_folders_holding_a_match() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        await SaveAsync(services, "Sugar", "S1");
        await SaveAsync(services, "Salt", "S2");
        using var view = await LoadedAsync(services);

        view.List.SearchText = "s2";

        view.List.ItemTree.Roots.Should().ContainSingle().Which.Should().BeSameAs(view.List.ItemTree.NoCategory);
        view.List.ItemTree.NoCategory.Items.Select(l => l.Item.Name).Should().Equal("Salt");
    });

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

    private async Task<ServiceProvider> KeeperAsync()
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true)]));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await UseCase<ICategoryEditor>(services).SaveAsync(new([new CategoryDetail(0, "Flour", "FLR-####")], [], []), Cancellation);
        await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        return services;
    }

    private static async Task<int> SaveAsync(ServiceProvider services, string name, string code)
    {
        var kg = (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        return await UseCase<IItemEditor>(services).SaveAsync(
            new ItemSaveRequest(new(0, code, name, null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []), null),
            Cancellation);
    }
}
