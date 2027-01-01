using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Settings;

/// <summary>Settings' tables typed straight into (LookupTableState), over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class LookupTableStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Rows_typed_added_and_removed_are_saved_together() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var editor = UseCase<IUnitOfMeasureEditor>(services);
        await editor.SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var state = new UnitsOfMeasureState(editor, Logger);
        using var _ = state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        await state.LoadCommand.ExecuteAsync();

        state.Rows.Single(r => r.Name == "sack").Abbreviation = "sck";
        state.SelectedRow = state.Rows.Single(r => r.Name == "kilogram");
        await state.RemoveCommand.ExecuteAsync();
        var added = state.NewRow();
        (added.Name, added.Abbreviation) = ("gram", "g");
        state.Rows.Add(added);
        state.HasUnsavedChanges.Should().BeTrue();
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.HasUnsavedChanges.Should().BeFalse();
        state.Rows.Select(r => (r.Name, r.Abbreviation)).Should().Equal(("gram", "g"), ("sack", "sck"));
    });

    [Test]
    public Task Another_pcs_save_shows_in_the_rows_with_nothing_typed_and_leaves_typed_ones_alone() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var editor = UseCase<ICategoryEditor>(services);
        await editor.SaveAsync(new([new CategoryDetail(0, "Dairy"), new CategoryDetail(0, "Flour")], [], []), Cancellation);
        var state = new CategoriesState(editor, Logger);
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Single(r => r.Name == "Flour").Name = "Bread Flour";

        var stored = await editor.GetAllAsync(Cancellation);
        await editor.SaveAsync(
            new([new CategoryDetail(0, "Sugar")], [stored.Single(c => c.Name == "Dairy") with { Name = "Dairy Goods" }, stored.Single(c => c.Name == "Flour") with { Name = "Plain Flour" }], []),
            Cancellation);
        await state.LoadCommand.ExecuteAsync();

        state.Rows.Select(r => r.Name).Should().BeEquivalentTo(["Dairy Goods", "Bread Flour", "Sugar"]);
    });

    [Test]
    public Task Ticking_default_on_a_location_unticks_the_others_and_the_old_default_can_then_be_removed() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var editor = UseCase<ILocationEditor>(services);
        await editor.SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var state = new LocationsState(editor, Logger);
        using var _ = state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        await state.LoadCommand.ExecuteAsync();

        state.SetDefault(state.Rows.Single(r => r.Name == "Chiller"), true);
        var ticked = state.Rows.Select(r => (r.Name, r.IsDefault)).ToList();
        state.SelectedRow = state.Rows.Single(r => r.Name == "Warehouse");
        await state.RemoveCommand.ExecuteAsync();
        state.Rows.Single().Address = "Back of the business";
        await state.SaveCommand.ExecuteAsync();

        ticked.Should().BeEquivalentTo([("Chiller", true), ("Warehouse", false)]);
        state.ErrorMessage.Should().BeNull();
        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle()
            .Which.Should().Match<LocationDetail>(l => l.Name == "Chiller" && l.IsDefault && l.Address == "Back of the business");
    });

    [Test]
    public Task A_refused_save_says_why_and_keeps_whats_typed() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var state = new CategoriesState(UseCase<ICategoryEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();
        var row = state.NewRow();
        row.Name = "Flour";
        state.Rows.Add(row);
        var same = state.NewRow();
        same.Name = "flour";
        state.Rows.Add(same);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().StartWith("There is already a category named 'flour'");
        state.Rows.Select(r => r.Name).Should().Equal("Flour", "flour");
    });

    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();
}
