using AwesomeAssertions;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.RawMaterials;

/// <summary>
/// Which optional fields the forms show (Settings → Optional Fields): read with the view's load, so the screen follows a
/// change the next time it's opened.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public class RawMaterialsStateOptionalFieldsTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Allergens_and_Tolerance_are_hidden_until_Settings_turns_them_on_and_a_load_follows() => UiThread.RunAsync(async () =>
    {
        var view = RawMaterialsViews.Create(CreateDbContextFactory());
        await view.LoadCommand.ExecuteAsync();
        (view.ShowAllergens, view.ShowTolerance).Should().Be((false, false));

        await new CostingDefaultsRepository(CreateDbContextFactory()).SetOptionalFieldsAsync(showAllergens: true, showTolerance: false, Cancellation);
        (view.ShowAllergens, view.ShowTolerance).Should().Be((false, false), "the screen reads them as it loads");

        await view.LoadCommand.ExecuteAsync();

        view.ErrorMessage.Should().BeNull();
        (view.ShowAllergens, view.ShowTolerance).Should().Be((true, false));
    });
}
