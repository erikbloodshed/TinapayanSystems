using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Settings;

/// <summary>Settings → Connected Applications (docs/adr/0038), over the use cases in process: a key made, shown once, and removed.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ConnectedAppsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_key_is_made_for_a_user_and_department_shown_until_the_tab_closes_and_removed() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await SeedUserAsync("bms", rights: [Right(AccessArea.MaterialTransfers, edit: true), Right(AccessArea.Returns, edit: true)]);
        await SeedUserAsync("gone", isActive: false);
        await SeedDepartmentAsync("Production");
        await SeedDepartmentAsync("Old Kitchen", isActive: false);
        var state = new ConnectedAppsState(UseCase<IAppKeys>(services), UseCase<IUserEditor>(services), UseCase<IDepartmentEditor>(services), new LoggerConfiguration().CreateLogger());

        await state.LoadCommand.ExecuteAsync();
        state.Opens = AppKeyUseChoice.Of(AppKeyUse.Production);
        state.Name.Should().Be("TinapayanBMS");
        (state.Users.Select(u => u.UserName).Single(), state.Department?.Name, state.CreateCommand.CanExecute()).Should().Be(("bms", "Production", false));
        state.User = state.Users[0];
        await state.CreateCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Made.Should().StartWith("mms").And.HaveLength(67);
        state.Keys.Select(k => (k.Name, k.User, k.Department, k.LastUsedAt)).Should().Equal(("TinapayanBMS", "bms (test)", "Production", null));
        await state.LoadCommand.ExecuteAsync();
        state.Made.Should().NotBeNull("the server telling the tab of the new key does not take it off the page");
        state.ForgetMade();
        state.Made.Should().BeNull();

        await state.RemoveAsync(state.Keys[0]);
        state.Keys.Should().BeEmpty();
        state.SuccessMessage.Should().Contain("TinapayanBMS's key removed");
    });

    [Test]
    public Task A_key_to_the_price_list_needs_no_user_or_department() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var state = new ConnectedAppsState(UseCase<IAppKeys>(services), UseCase<IUserEditor>(services), UseCase<IDepartmentEditor>(services), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();

        (state.Opens.Use, state.Name, state.AsksForProduction, state.CreateCommand.CanExecute()).Should().Be((AppKeyUse.Prices, "TinapayanRMS", false, true));
        state.Name = "Costing";
        state.Opens = AppKeyUseChoice.Of(AppKeyUse.Production);
        state.Name.Should().Be("Costing", "it was typed");
        state.CreateCommand.CanExecute().Should().BeFalse("production's needs a user and a department");
        state.Opens = AppKeyUseChoice.Of(AppKeyUse.Prices);
        await state.CreateCommand.ExecuteAsync();

        (state.ErrorMessage, state.MadeFor).Should().Be((null, "TinapayanRMS's Settings → TinapayanMMS"));
        state.Keys.Select(k => (k.Name, k.Opens, k.User, k.Department)).Should().Equal(("Costing", AppKeyUse.Prices, null, null));
    });
}
