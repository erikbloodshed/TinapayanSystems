using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Products;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Product Categories table: rows typed straight into, an add row, Remove, and one Save for every row added,
/// changed or removed, asking first about the removed ones; a load keeps what isn't saved.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public class ProductCategoriesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductCategoryEditor CreateEditor() =>
        new(new ProductCategoryRepository(CreateDbContextFactory()), new ProductCategoryValidator(), CreateUnitOfWork());

    private CostingDefaultsEditor CreateCostingDefaultsEditor() =>
        new(new CostingDefaultsRepository(CreateDbContextFactory()), new CostingParametersValidator(), new CostRecalculator(CreateDbContextFactory()));

    private ProductCategoriesState CreateState(bool confirm = true, List<string>? asked = null)
    {
        var state = new ProductCategoriesState(CreateEditor(), CreateCostingDefaultsEditor(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked?.Add(context.Input);
            context.SetOutput(confirm);
        });
        return state;
    }

    /// <summary>A row typed into the add row, as the table adds it.</summary>
    private static ProductCategoryRow Add(ProductCategoriesState state, string name)
    {
        var row = state.NewRow();
        row.Name = name;
        state.Rows.Add(row);
        return row;
    }

    private async Task<IReadOnlyList<string>> StoredNamesAsync() =>
        [.. (await CreateEditor().GetAllAsync(Cancellation)).Select(c => c.Name)];

    [Test]
    public Task A_load_shows_the_categories_in_name_order_with_nothing_to_save() => UiThread.RunAsync(async () =>
    {
        var editor = CreateEditor();
        await editor.AddAsync("Pastries", Cancellation);
        await editor.AddAsync("Breads", Cancellation);
        var state = CreateState();

        await state.LoadCommand.ExecuteAsync();

        state.Rows.Select(r => r.Name).Should().Equal("Breads", "Pastries");
        state.Defaults.Should().BeEquivalentTo(await CreateCostingDefaultsEditor().GetAsync(Cancellation), "a blank cell shows Costing Defaults' figure");
        state.HasUnsavedChanges.Should().BeFalse();
        state.SaveCommand.CanExecute().Should().BeFalse();
        state.DiscardCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task One_save_writes_every_row_added_and_changed() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().AddAsync("Breads", Cancellation);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();

        state.Rows.Single().WastagePercent = 5m;
        var cakes = Add(state, "Cakes");
        cakes.LaborPercent = 40m;
        Add(state, "Pastries");
        state.SaveCommand.CanExecute().Should().BeTrue();

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Product categories saved.");
        state.HasUnsavedChanges.Should().BeFalse();
        state.Rows.Should().OnlyContain(r => r.Id > 0);
        var stored = await CreateEditor().GetAllAsync(Cancellation);
        stored.Select(c => (c.Name, c.WastagePercent, c.LaborPercent)).Should().Equal(("Breads", 5m, null), ("Cakes", null, 40m), ("Pastries", null, null));
    });

    [Test]
    public Task A_new_row_left_blank_is_left_out() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        var row = Add(state, "Cakes");
        row.Name = "";

        state.HasUnsavedChanges.Should().BeFalse();
        Add(state, "Breads");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredNamesAsync()).Should().Equal("Breads");
        state.Rows.Select(r => r.Name).Should().Equal("Breads");
    });

    [Test]
    public Task A_row_with_figures_but_no_name_is_refused_and_nothing_is_written() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        Add(state, "Breads");
        state.Rows.Add(new ProductCategoryRow { MarkupPercent = 30m });

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("Name is required.");
        (await StoredNamesAsync()).Should().BeEmpty();
        state.HasUnsavedChanges.Should().BeTrue("what was typed stays to be put right");
    });

    [Test]
    public Task Remove_deletes_on_Save_after_asking() => UiThread.RunAsync(async () =>
    {
        var editor = CreateEditor();
        await editor.AddAsync("Breads", Cancellation);
        await editor.AddAsync("Cakes", Cancellation);
        await editor.AddAsync("Pies", Cancellation);
        List<string> asked = [];
        var state = CreateState(asked: asked);
        await state.LoadCommand.ExecuteAsync();
        state.RemoveCommand.CanExecute().Should().BeFalse("no row is picked");

        state.SelectedRow = state.Rows[1];
        await state.RemoveCommand.ExecuteAsync();
        state.SelectedRow = state.Rows[1];
        await state.RemoveCommand.ExecuteAsync();

        state.Rows.Select(r => r.Name).Should().Equal("Breads");
        (await StoredNamesAsync()).Should().HaveCount(3, "nothing is deleted until Save");

        await state.SaveCommand.ExecuteAsync();

        asked.Should().Equal("Delete the 'Cakes' and 'Pies' categories? Their products are left uncategorized. This can't be undone.");
        (await StoredNamesAsync()).Should().Equal("Breads");
        state.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task A_save_whose_deletion_is_declined_writes_nothing() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().AddAsync("Breads", Cancellation);
        List<string> asked = [];
        var state = CreateState(confirm: false, asked);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedRow = state.Rows.Single();
        await state.RemoveCommand.ExecuteAsync();
        Add(state, "Cakes");

        await state.SaveCommand.ExecuteAsync();

        asked.Should().Equal("Delete the 'Breads' category? Its products are left uncategorized. This can't be undone.");
        (await StoredNamesAsync()).Should().Equal("Breads");
        state.HasUnsavedChanges.Should().BeTrue();
    });

    [Test]
    public Task A_load_keeps_what_isnt_saved_and_brings_in_a_category_added_elsewhere() => UiThread.RunAsync(async () =>
    {
        var editor = CreateEditor();
        await editor.AddAsync("Breads", Cancellation);
        await editor.AddAsync("Cakes", Cancellation);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.Rows[0].Name = "Loaves";
        state.SelectedRow = state.Rows[1];
        await state.RemoveCommand.ExecuteAsync();
        Add(state, "Pies");

        // As a Products form's Category picker adds one.
        await editor.AddAsync("Muffins", Cancellation);
        await state.LoadCommand.ExecuteAsync();

        state.Rows.Select(r => r.Name).Should().Equal("Loaves", "Pies", "Muffins");
        state.HasUnsavedChanges.Should().BeTrue();
    });

    [Test]
    public Task Discard_puts_the_table_back_as_stored() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().AddAsync("Breads", Cancellation);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Single().Name = "Loaves";
        Add(state, "Cakes");

        await state.DiscardCommand.ExecuteAsync();

        state.Rows.Select(r => r.Name).Should().Equal("Breads");
        state.HasUnsavedChanges.Should().BeFalse();
        (await StoredNamesAsync()).Should().Equal("Breads");
    });
}
