using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Tests.Fixtures;
using TinapayanMMS.UseCases.Changes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TinapayanMMS.UseCases.Tests.Accounts;

/// <summary>IUserEditor: Settings → Users, an administrator's alone (docs/adr/0004).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class UserEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Only_an_administrator_manages_users()
    {
        var clerk = await SeedUserAsync("clerk", rights: [Right(AccessArea.Settings, edit: true)]);
        using var services = UseCasesAs(clerk);

        var listing = () => UseCase<IUserEditor>(services).ListAsync(Cancellation);

        await listing.Should().ThrowAsync<NoRightException>().WithMessage("Only an administrator can do that.");
    }

    [Test]
    public async Task A_new_users_rights_are_kept_as_given_edit_bringing_view_and_an_area_with_none_left_out()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);
        var editor = UseCase<IUserEditor>(services);

        var id = await editor.SaveAsync(
            new UserSaveRequest(0, "sup", "Supervisor", false, true,
                [new AreaRight(AccessArea.StockControl, false, false), new AreaRight(AccessArea.Items, false, true), new AreaRight(AccessArea.MaterialTransfers, true, false)],
                TestPassword, null),
            Cancellation);

        var saved = (await editor.ListAsync(Cancellation)).Single(u => u.Id == id);
        saved.Rights.Should().Equal(
            new AreaRight(AccessArea.Items, true, true),
            new AreaRight(AccessArea.MaterialTransfers, true, false));
    }

    [Test]
    public async Task Rights_kept_for_requisitions_and_releases_show_as_one_right_to_material_transfers()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        var ben = await SeedUserAsync("ben", rights: [Right(AccessArea.Items)]);
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Database.ExecuteSqlAsync(
                $"INSERT INTO user_access_rights (user_id, area, can_view, can_edit) VALUES ({ben.Id}, 'Requisitions', TRUE, FALSE), ({ben.Id}, 'Releases', TRUE, TRUE)",
                Cancellation);
        }

        using var services = UseCasesAs(admin);

        (await UseCase<IUserEditor>(services).ListAsync(Cancellation)).Single(u => u.Id == ben.Id).Rights.Should().Equal(
            [new AreaRight(AccessArea.Items, true, false), new AreaRight(AccessArea.MaterialTransfers, true, true)],
            "Settings → Users ticks what the rows grant together (docs/adr/0050), so the form does not read as changed");
    }

    [Test]
    public async Task A_new_user_needs_a_password()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);

        var saving = () => UseCase<IUserEditor>(services).SaveAsync(new UserSaveRequest(0, "sup", "Sup", false, true, [], null, null), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("Give the new user a password.");
    }

    [Test]
    public async Task The_last_active_administrator_stays_one()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);
        var editor = UseCase<IUserEditor>(services);
        var opened = (await editor.ListAsync(Cancellation)).Single();

        var demoting = () => editor.SaveAsync(new UserSaveRequest(admin.Id, "admin", "Admin", false, true, [], null, opened.UpdatedAt), Cancellation);

        await demoting.Should().ThrowAsync<BusinessRuleException>().WithMessage("MMS needs at least one active administrator*");
    }

    [Test]
    public async Task Two_users_cant_share_a_name_whatever_its_capitals()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);

        var saving = () => UseCase<IUserEditor>(services).SaveAsync(new UserSaveRequest(0, "ADMIN", "Another", false, true, [], TestPassword, null), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("There is already a user named admin.");
    }

    [Test]
    public async Task Making_a_user_inactive_ends_their_sessions()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("leaver");
        using var services = UseCasesAs(admin);
        using var anyone = UseCasesAs(null);
        await UseCase<ISignIn>(anyone).SignInAsync(new SignInRequest("leaver", TestPassword, "PC"), Cancellation);
        var editor = UseCase<IUserEditor>(services);
        var leaver = (await editor.ListAsync(Cancellation)).Single(u => u.UserName == "leaver");

        await editor.SaveAsync(new UserSaveRequest(leaver.Id, "leaver", leaver.FullName, false, false, [], null, leaver.UpdatedAt), Cancellation);

        await using var dbContext = CreateDbContext();
        dbContext.UserSessions.Single().EndedAt.Should().NotBeNull();
    }

    [Test]
    public async Task A_save_over_another_pcs_is_refused()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("sup");
        using var services = UseCasesAs(admin);
        var editor = UseCase<IUserEditor>(services);
        var opened = (await editor.ListAsync(Cancellation)).Single(u => u.UserName == "sup");
        var openedAs = SavedVersionRules.OpenedAs(opened.UpdatedAt);
        await editor.SaveAsync(new UserSaveRequest(opened.Id, "sup", "Changed elsewhere", false, true, [], null, openedAs), Cancellation);

        var saving = () => editor.SaveAsync(new UserSaveRequest(opened.Id, "sup", "Mine", false, true, [], null, openedAs), Cancellation);

        await saving.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task A_saved_user_is_published_for_every_app_to_reload()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);

        var id = await UseCase<IUserEditor>(services).SaveAsync(new UserSaveRequest(0, "sup", "Sup", false, true, [], TestPassword, null), Cancellation);

        services.GetRequiredService<RecordedChanges>().Published.Should().Equal((ChangeArea.Users, (long)id));
    }
}
