using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Settings;

/// <summary>Settings' Staff tab: a member added in a role, given another, made inactive, deleted.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StaffSettingsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_member_is_added_in_a_role_then_given_another_and_made_inactive() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();

        state.NewName = "Ben Cruz";
        state.NewRole = StaffRoles.ProductionSupervisor;
        await state.AddCommand.ExecuteAsync();

        state.SuccessMessage.Should().Be("Ben Cruz was added as Production Supervisor. Tick their other roles on their row.");
        var ben = state.Staff.Single();
        ben.SetRole(StaffRoles.QualityAssurance, true);
        ben.IsActive = false;
        ben.IsChanged.Should().BeTrue();
        await state.SaveAsync(ben);

        state.ErrorMessage.Should().BeNull();
        var saved = (await new StaffRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Single();
        (saved.Roles, saved.IsActive).Should().Be((StaffRoles.ProductionSupervisor | StaffRoles.QualityAssurance, false));
    });

    [Test]
    public Task A_member_with_every_role_cleared_isnt_saved_and_one_deleted_goes() => UiThread.RunAsync(async () =>
    {
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        var state = await LoadedStateAsync();
        using var answer = state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        var ana = state.Staff.Single();

        ana.SetRole(StaffRoles.ProductionPlanner, false);
        await state.SaveAsync(ana);
        state.ErrorMessage.Should().Be("Tick at least one of Ana Reyes's roles.");

        await state.DeleteAsync(ana);
        state.Staff.Should().BeEmpty();
    });

    private async Task<StaffSettingsState> LoadedStateAsync()
    {
        var state = new StaffSettingsState(new StaffRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
