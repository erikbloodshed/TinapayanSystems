using FluentValidation;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.UseCases.SubAssemblies;

/// <summary>
/// What the Sub-Assemblies list does to a role, its folders: adds one after the others, renames one, deletes one; and
/// Settings' Roles table (<see cref="ILookupTableEditor{TItem}"/>), whose Save writes every changed row and the roles'
/// order at once, turning a role product-owned or back among them. A refusal is a <see cref="BusinessRuleException"/>,
/// in words for the shop's staff.
/// </summary>
public interface ISubAssemblyRoleEditor : ILookupTableEditor<SubAssemblyRole>
{
    /// <summary>Adds a role named <paramref name="name"/> after the others, refused when one has the name in any case; the role as saved, with its id.</summary>
    Task<SubAssemblyRole> AddAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Renames <paramref name="role"/>, keeping its place, whether products own it and whether it goes into other sections;
    /// refused when another has the name in any case.
    /// </summary>
    Task RenameAsync(SubAssemblyRole role, string name, CancellationToken cancellationToken);

    /// <summary>
    /// How many sub-assemblies a save turning role <paramref name="roleId"/> product-owned (<paramref name="makeOwned"/>),
    /// or back, would move between products and the Sub-Assemblies screen.
    /// </summary>
    Task<int> CountOwnershipChangesAsync(int roleId, bool makeOwned, CancellationToken cancellationToken);

    /// <summary>Deletes the role with <paramref name="id"/>; the Packaging role, and one anything is in, are refused.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISubAssemblyRoleEditor"/>
public sealed class SubAssemblyRoleEditor(ISubAssemblyRoleRepository roleRepository, IValidator<SubAssemblyRole> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<SubAssemblyRole>(unitOfWork, "role"), ISubAssemblyRoleEditor
{
    public override Task<IReadOnlyList<SubAssemblyRole>> GetAllAsync(CancellationToken cancellationToken) => roleRepository.GetAllAsync(cancellationToken);

    public Task<int> CountOwnershipChangesAsync(int roleId, bool makeOwned, CancellationToken cancellationToken) =>
        roleRepository.CountOwnershipChangesAsync(roleId, makeOwned, cancellationToken);

    public async Task<SubAssemblyRole> AddAsync(string name, CancellationToken cancellationToken)
    {
        var added = new SubAssemblyRole { Name = name };
        Ensure(added);
        await EnsureNameFreeAsync(name, 0, cancellationToken);

        // AddAsync fills in the saved id.
        await roleRepository.AddAsync(added, cancellationToken);
        return added;
    }

    public async Task RenameAsync(SubAssemblyRole role, string name, CancellationToken cancellationToken)
    {
        // Async, so a refusal fails the task, as AddAsync's does, rather than throwing as it's called.
        var renamed = new SubAssemblyRole
        {
            Id = role.Id,
            Name = name,
            SortOrder = role.SortOrder,
            IsPackaging = role.IsPackaging,
            IsProductOwned = role.IsProductOwned,
            CanGoIntoOtherSections = role.CanGoIntoOtherSections,
        };
        Ensure(renamed);
        await EnsureNameFreeAsync(name, role.Id, cancellationToken);
        await roleRepository.UpdateAsync(renamed, cancellationToken);
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken) => roleRepository.DeleteAsync(id, cancellationToken);

    protected override int IdOf(SubAssemblyRole item) => item.Id;

    protected override string NameOf(SubAssemblyRole item) => item.Name;

    protected override void Ensure(SubAssemblyRole item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    // An update moves the role's sub-assemblies when Product-owned is turned on or off, in the save's transaction.
    protected override Task AddOneAsync(SubAssemblyRole item, CancellationToken cancellationToken) => roleRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(SubAssemblyRole item, CancellationToken cancellationToken) => roleRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => roleRepository.DeleteAsync(id, cancellationToken);

    protected override Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken) => roleRepository.ReorderAsync(ids, cancellationToken);
}
