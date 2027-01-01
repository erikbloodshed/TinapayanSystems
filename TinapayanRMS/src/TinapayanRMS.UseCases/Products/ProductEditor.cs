using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing.Versions;

namespace TinapayanRMS.UseCases.Products;

/// <summary>
/// What can be done to a product: checked, saved with its recipe, packaging, costing and tags (with its versions, all or nothing),
/// deleted to the Deleted folder, restored, deleted for good, cloned or made a variant of, given Settings' costing, and a
/// version's note set. A refusal is a <see cref="BusinessRuleException"/>, in words for the business's staff.
/// </summary>
public interface IProductEditor
{
    /// <summary>Refuses a product its fields can't be saved as (the product's validator).</summary>
    void EnsureValid(Product product);

    /// <summary>Refuses a costing its percentages can't be saved as (the costing's validator).</summary>
    void EnsureValid(CostingParameters costing);

    /// <summary>
    /// Saves the product and what the form changed with it, with its versions, all or nothing (VersionedSaves); the product
    /// as saved and its detail, read back. Refused as <see cref="EnsureValid(Product)"/> and
    /// <see cref="EnsureValid(CostingParameters)"/> refuse, and over a save made since the form took it.
    /// </summary>
    Task<ProductSaved> SaveAsync(ProductSaveRequest request, DateTime savedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Moves products to the Deleted folder, where each can be restored as it is: all of them, or none when one is refused,
    /// which the message then names. Refused while another product links its packaging, or while a composite holds it, those
    /// deleted with it included, as it can be restored without it.
    /// </summary>
    Task DeleteAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken);

    /// <summary>Takes a product out of the Deleted folder, back to its own.</summary>
    Task RestoreAsync(int productId, CancellationToken cancellationToken);

    /// <summary>Deletes a product for good, with its own sub-recipes; the ones it links stay.</summary>
    Task DeletePermanentlyAsync(int productId, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a product named <paramref name="name"/> from <paramref name="sourceProductId"/> as saved: a clone, its own copy
    /// of everything, or a variant, linking its recipe and packaging; its id. Its first version says where it came from
    /// (<see cref="ProductEditor.ClonedFrom"/>, <see cref="ProductEditor.VariantOf"/>).
    /// </summary>
    Task<int> MakeFromAsync(int sourceProductId, string name, bool isVariant, DateTime savedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Gives each product in <paramref name="costings"/> the labor, overhead and administrative percentages given for it (its
    /// category's costing defaults, as the Products list worked them out for its question), its markup left as it is, each it
    /// changes with a version; their names.
    /// </summary>
    Task<IReadOnlyList<string>> ApplyCostingAsync(
        IReadOnlyList<(int ProductId, OperatingCostPercents Costing)> costings, DateTime savedAt, CancellationToken cancellationToken);

    /// <summary>Gives a version a new note, or takes it away (null or blank). Refused when it's too long.</summary>
    Task SetVersionNoteAsync(int versionId, string? note, CancellationToken cancellationToken);

    /// <summary>
    /// A tag typed into a product's Tags box: the tag with that name in any case, or a new one, added at once (outside the
    /// product's Save, as a category typed into its picker is). Refused when the name can't be a tag's.
    /// </summary>
    Task<ProductTag> AddTagAsync(string name, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductEditor"/>
public sealed class ProductEditor(
    IProductRepository productRepository,
    IProductVersionRepository versionRepository,
    IProductCloner cloner,
    VersionedSaves versionedSaves,
    IValidator<Product> validator,
    IValidator<CostingParameters> costingValidator,
    IProductTagEditor tagEditor,
    IProductTagRepository tagRepository,
    IUnitOfWork unitOfWork) : IProductEditor
{
    /// <summary>How a clone's first version names where it came from: "Cloned from Pandesal, version 4".</summary>
    public const string ClonedFrom = "Cloned from";

    /// <summary>How a variant's first version names where it came from: "Variant of Pandesal, version 4".</summary>
    public const string VariantOf = "Variant of";

    public void EnsureValid(Product product) => Ensure(validator.Validate(product));

    public void EnsureValid(CostingParameters costing) => Ensure(costingValidator.Validate(costing));

    public async Task<ProductSaved> SaveAsync(ProductSaveRequest request, DateTime savedAt, CancellationToken cancellationToken)
    {
        EnsureValid(request.Product);
        EnsureValid(request.Costing);
        if (request.TagIds is not { } tagIds)
        {
            return await SaveVersionedAsync();
        }

        // The tags in the same transaction as the rest, after it, so a new product has its id.
        return await unitOfWork.RunAsync(async () =>
        {
            var saved = await SaveVersionedAsync();
            await tagRepository.SetTagsAsync(saved.Id, tagIds, cancellationToken);
            return saved;
        }, cancellationToken);

        Task<ProductSaved> SaveVersionedAsync() => versionedSaves.SaveProductAsync(
            request.Product,
            request.Recipe,
            request.PackagingLink,
            request.PackagingLines,
            request.BulkPackaging,
            request.CostingChanged ? request.Costing : null,
            request.ChangesSharing,
            savedAt,
            cancellationToken);
    }

    public async Task<ProductTag> AddTagAsync(string name, CancellationToken cancellationToken)
    {
        var given = name.Trim();
        return (await tagEditor.GetAllAsync(cancellationToken)).FirstOrDefault(t => string.Equals(t.Name, given, StringComparison.OrdinalIgnoreCase))
            ?? await tagEditor.AddAsync(given, cancellationToken);
    }

    public Task DeleteAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken) => unitOfWork.RunAsync(async () =>
    {
        foreach (var product in products)
        {
            try
            {
                await productRepository.DeleteAsync(product.Id, cancellationToken);
            }
            catch (BusinessRuleException refused) when (products.Count > 1)
            {
                throw new BusinessRuleException($"{product.Name}: {refused.Message}", refused);
            }
        }

        return true;
    }, cancellationToken);

    public Task RestoreAsync(int productId, CancellationToken cancellationToken) => productRepository.RestoreAsync(productId, cancellationToken);

    public Task DeletePermanentlyAsync(int productId, CancellationToken cancellationToken) =>
        productRepository.DeletePermanentlyAsync(productId, cancellationToken);

    public Task<int> MakeFromAsync(int sourceProductId, string name, bool isVariant, DateTime savedAt, CancellationToken cancellationToken) =>
        versionedSaves.MakeProductFromAsync(
            sourceProductId,
            name,
            isVariant ? cloner.CreateVariantAsync : cloner.CloneAsync,
            isVariant ? VariantOf : ClonedFrom,
            savedAt,
            cancellationToken);

    public Task<IReadOnlyList<string>> ApplyCostingAsync(
        IReadOnlyList<(int ProductId, OperatingCostPercents Costing)> costings, DateTime savedAt, CancellationToken cancellationToken) =>
        versionedSaves.ApplyCostingAsync(costings, savedAt, cancellationToken);

    public Task SetVersionNoteAsync(int versionId, string? note, CancellationToken cancellationToken) =>
        versionRepository.SetNoteAsync(versionId, note, cancellationToken);

    private static void Ensure(FluentValidation.Results.ValidationResult validation)
    {
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }
}
