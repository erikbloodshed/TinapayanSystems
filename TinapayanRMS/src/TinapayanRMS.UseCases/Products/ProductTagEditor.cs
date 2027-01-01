using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.UseCases.Products;

/// <summary>
/// Settings' Product Tags table (<see cref="ILookupTableEditor{TItem}"/>), whose Save writes every changed row at once, and
/// a tag typed into a product's Tags box, added at once (<see cref="AddAsync"/>). Deleting a tag takes it off its products.
/// A refusal is a <see cref="BusinessRuleException"/>, in words for the business's staff.
/// </summary>
public interface IProductTagEditor : ILookupTableEditor<ProductTag>
{
    /// <summary>Adds a tag named <paramref name="name"/>, refused when one has the name in any case; the tag as saved, with its id.</summary>
    Task<ProductTag> AddAsync(string name, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductTagEditor"/>
public sealed class ProductTagEditor(IProductTagRepository tagRepository, IValidator<ProductTag> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<ProductTag>(unitOfWork, "tag"), IProductTagEditor
{
    public override Task<IReadOnlyList<ProductTag>> GetAllAsync(CancellationToken cancellationToken) => tagRepository.GetAllAsync(cancellationToken);

    public async Task<ProductTag> AddAsync(string name, CancellationToken cancellationToken)
    {
        var added = new ProductTag { Name = name.Trim() };
        Ensure(added);
        await EnsureNameFreeAsync(added.Name, 0, cancellationToken);

        // AddAsync fills in the saved id.
        await tagRepository.AddAsync(added, cancellationToken);
        return added;
    }

    protected override int IdOf(ProductTag item) => item.Id;

    protected override string NameOf(ProductTag item) => item.Name;

    protected override void Ensure(ProductTag item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    protected override Task AddOneAsync(ProductTag item, CancellationToken cancellationToken) => tagRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(ProductTag item, CancellationToken cancellationToken) => tagRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => tagRepository.DeleteAsync(id, cancellationToken);
}
