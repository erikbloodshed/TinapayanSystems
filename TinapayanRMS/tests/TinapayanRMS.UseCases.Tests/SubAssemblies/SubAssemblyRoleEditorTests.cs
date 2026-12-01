using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.SubAssemblies;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.SubAssemblies;

/// <summary>What the Sub-Assemblies list does to a role: added after the others, renamed in place, refused with why.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SubAssemblyRoleEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_role_added_comes_back_with_its_id()
    {
        var added = await CreateEditor().AddAsync("Filling", Cancellation);

        added.Id.Should().BePositive();
        (await new SubAssemblyRoleRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Should().ContainSingle(r => r.Id == added.Id && r.Name == "Filling");
    }

    [Test]
    public async Task A_name_the_roles_cannot_take_is_refused()
    {
        await CreateEditor().Awaiting(e => e.AddAsync("", Cancellation)).Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task A_rename_keeps_the_roles_place_and_ownership()
    {
        var roleId = await AddRoleAsync("Dough", sortOrder: 3, isProductOwned: true);
        var repository = new SubAssemblyRoleRepository(CreateDbContextFactory());
        var role = (await repository.GetAllAsync(Cancellation)).Single(r => r.Id == roleId);

        await CreateEditor().RenameAsync(role, "Bread Dough", Cancellation);

        var renamed = (await repository.GetAllAsync(Cancellation)).Single(r => r.Id == roleId);
        (renamed.Name, renamed.SortOrder, renamed.IsProductOwned).Should().Be(("Bread Dough", 3, true));
    }

    [Test]
    public async Task Settings_one_save_writes_the_roles_in_the_tables_order_an_added_one_among_them()
    {
        var doughId = await AddRoleAsync("Dough", sortOrder: 1);
        var fillingId = await AddRoleAsync("Filling", sortOrder: 2);
        var editor = CreateEditor();
        var stored = await editor.GetAllAsync(Cancellation);
        var glaze = new SubAssemblyRole { Name = "Glaze" };

        await editor.SaveAsync(
            new LookupTableChanges<SubAssemblyRole>([glaze], [], [], [stored.Single(r => r.Id == fillingId), glaze, stored.Single(r => r.Id == doughId)]),
            Cancellation);

        (await editor.GetAllAsync(Cancellation)).Select(r => (r.Name, r.SortOrder)).Should().Equal(("Filling", 1), ("Glaze", 2), ("Dough", 3));
    }

    [Test]
    public async Task A_role_the_list_cannot_take_is_refused_before_anything_is_asked()
    {
        CreateEditor().Invoking(e => e.EnsureValid(new LookupTableChanges<SubAssemblyRole>([new SubAssemblyRole { Name = "" }], [], [])))
            .Should().Throw<BusinessRuleException>();
    }

    [Test]
    public async Task The_lists_add_and_rename_refuse_a_name_a_role_has_in_another_case()
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var editor = CreateEditor();
        var filling = await editor.AddAsync("Filling", Cancellation);

        await editor.Awaiting(e => e.AddAsync("dough", Cancellation)).Should().ThrowAsync<BusinessRuleException>();
        await editor.Awaiting(e => e.RenameAsync(filling, "DOUGH", Cancellation)).Should().ThrowAsync<BusinessRuleException>();

        (await editor.GetAllAsync(Cancellation)).Select(r => r.Name).Should().Equal("Dough", "Filling");
    }

    private SubAssemblyRoleEditor CreateEditor() =>
        new(new SubAssemblyRoleRepository(CreateDbContextFactory()), new SubAssemblyRoleValidator(), CreateUnitOfWork());
}
