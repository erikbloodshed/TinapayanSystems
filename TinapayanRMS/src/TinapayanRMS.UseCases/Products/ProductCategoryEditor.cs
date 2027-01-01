using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.UseCases.Products;

/// <summary>
/// What the Products forms' Category picker does, adding a category typed into it, and Settings' Product Categories table
/// (<see cref="ILookupTableEditor{TItem}"/>), whose Save writes every changed row at once; deleting a category leaves its
/// products uncategorized. A refusal is a <see cref="BusinessRuleException"/>, in words for the business's staff.
/// </summary>
public interface IProductCategoryEditor : ILookupTableEditor<ProductCategory>
{
    /// <summary>Refuses a name a category can't take, before anything is written.</summary>
    void EnsureValid(string name);

    /// <summary>Adds a category named <paramref name="name"/>, refused when one has the name in any case; the category as saved, with its id.</summary>
    Task<ProductCategory> AddAsync(string name, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductCategoryEditor"/>
public sealed class ProductCategoryEditor(IProductCategoryRepository categoryRepository, IValidator<ProductCategory> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<ProductCategory>(unitOfWork, "category"), IProductCategoryEditor
{
    public void EnsureValid(string name) => Ensure(new ProductCategory { Name = name });

    public override Task<IReadOnlyList<ProductCategory>> GetAllAsync(CancellationToken cancellationToken) => categoryRepository.GetAllAsync(cancellationToken);

    public async Task<ProductCategory> AddAsync(string name, CancellationToken cancellationToken)
    {
        var added = new ProductCategory { Name = name };
        Ensure(added);
        await EnsureNameFreeAsync(name, 0, cancellationToken);

        // AddAsync fills in the saved id.
        await categoryRepository.AddAsync(added, cancellationToken);
        return added;
    }

    protected override int IdOf(ProductCategory item) => item.Id;

    protected override string NameOf(ProductCategory item) => item.Name;

    protected override void Ensure(ProductCategory item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    protected override Task AddOneAsync(ProductCategory item, CancellationToken cancellationToken) => categoryRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(ProductCategory item, CancellationToken cancellationToken) => categoryRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => categoryRepository.DeleteAsync(id, cancellationToken);
}
