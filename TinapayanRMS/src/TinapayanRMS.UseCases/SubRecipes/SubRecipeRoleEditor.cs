using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.UseCases.SubRecipes;

/// <summary>
/// What the Sub-Recipes list does to a role, its folders: adds one after the others, renames one, deletes one; and
/// Settings' Recipe Roles table (<see cref="ILookupTableEditor{TItem}"/>), whose Save writes every changed row and the roles'
/// order at once, turning a role product-owned or back among them. A refusal is a <see cref="BusinessRuleException"/>,
/// in words for the business's staff.
/// </summary>
public interface ISubRecipeRoleEditor : ILookupTableEditor<SubRecipeRole>
{
    /// <summary>Adds a role named <paramref name="name"/> after the others, refused when one has the name in any case; the role as saved, with its id.</summary>
    Task<SubRecipeRole> AddAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Renames <paramref name="role"/>, keeping its place, whether products own it and whether it goes into other sections;
    /// refused when another has the name in any case.
    /// </summary>
    Task RenameAsync(SubRecipeRole role, string name, CancellationToken cancellationToken);

    /// <summary>
    /// How many sub-recipes a save turning role <paramref name="roleId"/> product-owned (<paramref name="makeOwned"/>),
    /// or back, would move between products and the Sub-Recipes screen.
    /// </summary>
    Task<int> CountOwnershipChangesAsync(int roleId, bool makeOwned, CancellationToken cancellationToken);

    /// <summary>Deletes the role with <paramref name="id"/>; the Packaging role, and one anything is in, are refused.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISubRecipeRoleEditor"/>
public sealed class SubRecipeRoleEditor(ISubRecipeRoleRepository roleRepository, IValidator<SubRecipeRole> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<SubRecipeRole>(unitOfWork, "role"), ISubRecipeRoleEditor
{
    public override Task<IReadOnlyList<SubRecipeRole>> GetAllAsync(CancellationToken cancellationToken) => roleRepository.GetAllAsync(cancellationToken);

    public Task<int> CountOwnershipChangesAsync(int roleId, bool makeOwned, CancellationToken cancellationToken) =>
        roleRepository.CountOwnershipChangesAsync(roleId, makeOwned, cancellationToken);

    public async Task<SubRecipeRole> AddAsync(string name, CancellationToken cancellationToken)
    {
        var added = new SubRecipeRole { Name = name };
        Ensure(added);
        await EnsureNameFreeAsync(name, 0, cancellationToken);

        // AddAsync fills in the saved id.
        await roleRepository.AddAsync(added, cancellationToken);
        return added;
    }

    public async Task RenameAsync(SubRecipeRole role, string name, CancellationToken cancellationToken)
    {
        // Async, so a refusal fails the task, as AddAsync's does, rather than throwing as it's called.
        var renamed = new SubRecipeRole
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

    protected override int IdOf(SubRecipeRole item) => item.Id;

    protected override string NameOf(SubRecipeRole item) => item.Name;

    protected override void Ensure(SubRecipeRole item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    // An update moves the role's sub-recipes when Product-owned is turned on or off, in the save's transaction.
    protected override Task AddOneAsync(SubRecipeRole item, CancellationToken cancellationToken) => roleRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(SubRecipeRole item, CancellationToken cancellationToken) => roleRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => roleRepository.DeleteAsync(id, cancellationToken);

    protected override Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken) => roleRepository.ReorderAsync(ids, cancellationToken);
}
