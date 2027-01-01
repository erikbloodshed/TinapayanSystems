using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Products;

/// <summary>
/// What the Products list does to its products and folders: moves and renames products, adds tags to them or takes tags
/// off, and adds, renames, moves and deletes folders. A move or rename over a save made since <c>checks</c> were taken is
/// refused (SavedVersionRules), as a <see cref="BusinessRuleException"/>.
/// </summary>
public interface IProductListEditor
{
    /// <summary>Puts products in other folders, and folders, with all they hold, somewhere else: all of them, or none when one is refused.</summary>
    Task MoveAsync(
        IReadOnlyCollection<ProductMove> products,
        IReadOnlyCollection<ProductFolderMove> folders,
        IReadOnlyCollection<SavedVersionCheck> checks,
        CancellationToken cancellationToken);

    /// <summary>Renames a product.</summary>
    Task RenameAsync(int productId, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken);

    /// <summary>Adds a folder; it's given its saved id.</summary>
    Task AddFolderAsync(ProductFolder folder, CancellationToken cancellationToken);

    /// <summary>Renames a folder.</summary>
    Task RenameFolderAsync(int folderId, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a folder and nothing in it: what it holds goes up into the folder it was in, or to the top of the list.
    /// </summary>
    Task DeleteFolderAsync(int folderId, CancellationToken cancellationToken);

    /// <summary>
    /// Each of <paramref name="productIds"/> carries <paramref name="tagIds"/> too, beside its own, at once, as a move saves:
    /// the list's Add Tags. Not in the products' versions, as tags never are, and their saved time stays as it is.
    /// </summary>
    Task AddTagsAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken);

    /// <summary>
    /// Each of <paramref name="productIds"/> no longer carries <paramref name="tagIds"/>, at once, as a move saves: the list's
    /// Remove Tags. The tags themselves stay, for other products.
    /// </summary>
    Task RemoveTagsAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductListEditor"/>
public sealed class ProductListEditor(
    IProductRepository productRepository,
    IProductFolderRepository folderRepository,
    IProductTagRepository tagRepository,
    IUnitOfWork unitOfWork)
    : IProductListEditor
{
    public Task AddTagsAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken) =>
        tagRepository.AddLinksAsync(productIds, tagIds, cancellationToken);

    public Task RemoveTagsAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken) =>
        tagRepository.RemoveLinksAsync(productIds, tagIds, cancellationToken);

    public Task MoveAsync(
        IReadOnlyCollection<ProductMove> products,
        IReadOnlyCollection<ProductFolderMove> folders,
        IReadOnlyCollection<SavedVersionCheck> checks,
        CancellationToken cancellationToken) => unitOfWork.RunAsync(async () =>
        {
            await productRepository.MoveAsync(products, checks, cancellationToken);
            foreach (var folder in folders)
            {
                await folderRepository.MoveAsync(folder, cancellationToken);
            }

            return true;
        }, cancellationToken);

    public Task RenameAsync(int productId, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken) =>
        productRepository.RenameAsync(productId, name, checks, cancellationToken);

    public Task AddFolderAsync(ProductFolder folder, CancellationToken cancellationToken) => folderRepository.AddAsync(folder, cancellationToken);

    public Task RenameFolderAsync(int folderId, string name, CancellationToken cancellationToken) =>
        folderRepository.RenameAsync(folderId, name, cancellationToken);

    public Task DeleteFolderAsync(int folderId, CancellationToken cancellationToken) => folderRepository.DeleteAsync(folderId, cancellationToken);
}
