using AwesomeAssertions;
using Serilog;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>Settings → Optional Fields: both off until ticked, each saved as it's ticked, for the whole shop.</summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public class OptionalFieldsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private OptionalFieldsState CreateState() =>
        new(
            new CostingDefaultsEditor(
                new CostingDefaultsRepository(CreateDbContextFactory()),
                new CostingParametersValidator(),
                new CostRecalculator(CreateDbContextFactory())),
            new LoggerConfiguration().CreateLogger());

    [Test]
    public Task Both_fields_are_off_until_ticked() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.IsLoaded.Should().BeFalse("the boxes wait for what's saved");

        await state.LoadCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.IsLoaded.Should().BeTrue();
        (state.ShowAllergens, state.ShowTolerance).Should().Be((false, false));
    });

    [Test]
    public Task Each_box_is_saved_as_its_ticked_and_read_back() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();

        await state.SetShowToleranceAsync(true);
        await state.SetShowAllergensAsync(true);
        await state.SetShowAllergensAsync(false);

        state.ErrorMessage.Should().BeNull();
        (state.ShowAllergens, state.ShowTolerance).Should().Be((false, true));
        var reloaded = CreateState();
        await reloaded.LoadCommand.ExecuteAsync();
        (reloaded.ShowAllergens, reloaded.ShowTolerance).Should().Be((false, true));
    });
}
