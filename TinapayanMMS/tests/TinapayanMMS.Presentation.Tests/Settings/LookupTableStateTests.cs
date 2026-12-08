using AwesomeAssertions;
using Serilog;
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
        await editor.SaveAsync(new([new CategoryDetail(0, "Dairy", null), new CategoryDetail(0, "Flour", null)], [], []), Cancellation);
        var state = new CategoriesState(editor, Logger);
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Single(r => r.Name == "Flour").CodeFormat = "FLR-####";

        var stored = await editor.GetAllAsync(Cancellation);
        await editor.SaveAsync(
            new([new CategoryDetail(0, "Sugar", null)], [stored.Single(c => c.Name == "Dairy") with { CodeFormat = "DRY-###" }, stored.Single(c => c.Name == "Flour") with { CodeFormat = "F-##" }], []),
            Cancellation);
        await state.LoadCommand.ExecuteAsync();

        state.Rows.Select(r => (r.Name, r.CodeFormat)).Should().BeEquivalentTo([("Dairy", "DRY-###"), ("Flour", "FLR-####"), ("Sugar", "")]);
    });

    [Test]
    public Task A_saved_location_cant_be_removed_from_the_table() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var state = new LocationsState(UseCase<ILocationEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();

        state.SelectedRow = state.Rows.Single();

        state.RemoveCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task A_refused_save_says_why_and_keeps_whats_typed() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var state = new CategoriesState(UseCase<ICategoryEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();
        var row = state.NewRow();
        (row.Name, row.CodeFormat) = ("Flour", "FLR");
        state.Rows.Add(row);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().StartWith("A code format has one run of #");
        state.Rows.Single().CodeFormat.Should().Be("FLR");
    });

    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();
}
