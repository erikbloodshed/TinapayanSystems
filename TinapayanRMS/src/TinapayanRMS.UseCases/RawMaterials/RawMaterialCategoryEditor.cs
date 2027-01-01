using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.UseCases.RawMaterials;

/// <summary>
/// What the Raw Materials screen does to a category, its list's folders and its forms' Category picker: adds one of a kind,
/// renames one, deletes one; and Settings' Material Categories table (<see cref="ILookupTableEditor{TItem}"/>), whose
/// Save writes every changed row at once. A category's type changes only when everything in it fits the new one, and one
/// with materials in it can't be deleted. A refusal is a <see cref="BusinessRuleException"/>, in words for the business's
/// staff.
/// </summary>
public interface IRawMaterialCategoryEditor : ILookupTableEditor<RawMaterialCategory>
{
    /// <summary>Refuses a name a category of <paramref name="type"/> can't take, before anything is asked or written.</summary>
    void EnsureValid(string name, RawMaterialCategoryType type);

    /// <summary>
    /// Adds a category of <paramref name="type"/> named <paramref name="name"/>, refused when one of any type has the name in
    /// any case; the category as saved, with its id.
    /// </summary>
    Task<RawMaterialCategory> AddAsync(string name, RawMaterialCategoryType type, CancellationToken cancellationToken);

    /// <summary>Renames <paramref name="category"/>, keeping its type; refused when another has the name in any case.</summary>
    Task RenameAsync(RawMaterialCategory category, string name, CancellationToken cancellationToken);

    /// <summary>Deletes the category with <paramref name="id"/>; the database refuses one with materials in it.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IRawMaterialCategoryEditor"/>
public sealed class RawMaterialCategoryEditor(IRawMaterialCategoryRepository categoryRepository, IValidator<RawMaterialCategory> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<RawMaterialCategory>(unitOfWork, "category"), IRawMaterialCategoryEditor
{
    public void EnsureValid(string name, RawMaterialCategoryType type) => Ensure(new RawMaterialCategory { Name = name, Type = type });

    public override Task<IReadOnlyList<RawMaterialCategory>> GetAllAsync(CancellationToken cancellationToken) => categoryRepository.GetAllAsync(cancellationToken);

    public async Task<RawMaterialCategory> AddAsync(string name, RawMaterialCategoryType type, CancellationToken cancellationToken)
    {
        var added = new RawMaterialCategory { Name = name, Type = type };
        Ensure(added);
        await EnsureNameFreeAsync(name, 0, cancellationToken);

        // AddAsync fills in the saved id.
        await categoryRepository.AddAsync(added, cancellationToken);
        return added;
    }

    public async Task RenameAsync(RawMaterialCategory category, string name, CancellationToken cancellationToken)
    {
        var renamed = new RawMaterialCategory { Id = category.Id, Name = name, Type = category.Type };
        Ensure(renamed);
        await EnsureNameFreeAsync(name, category.Id, cancellationToken);
        await categoryRepository.UpdateAsync(renamed, cancellationToken);
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken) => categoryRepository.DeleteAsync(id, cancellationToken);

    protected override int IdOf(RawMaterialCategory item) => item.Id;

    protected override string NameOf(RawMaterialCategory item) => item.Name;

    protected override void Ensure(RawMaterialCategory item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    // The repository checks a type change against the category's materials (RawMaterialRules.EnsureCategoryTypeCanChange).
    protected override Task AddOneAsync(RawMaterialCategory item, CancellationToken cancellationToken) => categoryRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(RawMaterialCategory item, CancellationToken cancellationToken) => categoryRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => categoryRepository.DeleteAsync(id, cancellationToken);
}
