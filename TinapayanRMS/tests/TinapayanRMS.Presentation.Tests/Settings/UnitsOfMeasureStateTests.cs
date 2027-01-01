using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Units of Measure table (what every table shares is ProductCategoriesStateTests'): a name typed in capitals
/// is saved in lowercase and isn't a change on its own, and Save asks before deleting.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class UnitsOfMeasureStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private UnitOfMeasureEditor CreateEditor() =>
        new(new UnitOfMeasureRepository(CreateDbContextFactory()), new UnitOfMeasureValidator(), CreateUnitOfWork());

    private UnitsOfMeasureState CreateState(List<string>? asked = null)
    {
        var state = new UnitsOfMeasureState(CreateEditor(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked?.Add(context.Input);
            context.SetOutput(true);
        });
        return state;
    }

    [Test]
    public Task Rows_typed_in_are_saved_with_names_in_lowercase() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        var row = state.NewRow();
        row.Name = "Kilogram";
        row.Abbreviation = "kg";
        state.Rows.Add(row);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Units of measure saved.");
        state.Rows.Select(r => (r.Name, r.Abbreviation)).Should().Equal(("kilogram", "kg"));

        state.Rows.Single().Name = "KILOGRAM";
        state.HasUnsavedChanges.Should().BeFalse("it is saved as the same name");
    });

    [Test]
    public Task Save_asks_before_deleting_the_units_removed() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().SaveAsync(
            new LookupTableChanges<Domain.Entities.UnitOfMeasure>(
                [new() { Name = "gram", Abbreviation = "g" }, new() { Name = "kilogram", Abbreviation = "kg" }], [], []),
            Cancellation);
        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();

        foreach (var row in state.Rows.ToList())
        {
            state.SelectedRow = row;
            await state.RemoveCommand.ExecuteAsync();
        }

        await state.SaveCommand.ExecuteAsync();

        asked.Should().Equal("Delete 'gram' and 'kilogram'? This cannot be undone.");
        (await CreateEditor().GetAllAsync(Cancellation)).Should().BeEmpty();
    });
}
