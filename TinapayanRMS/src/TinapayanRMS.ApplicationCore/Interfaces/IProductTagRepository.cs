using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>The products' tags (<see cref="ProductTag"/>) and which products carry each (<see cref="ProductTagLink"/>).</summary>
public interface IProductTagRepository
{
    /// <summary>Every tag, by name.</summary>
    Task<IReadOnlyList<ProductTag>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Every product's tags, deleted products' too, by product then tag.</summary>
    Task<IReadOnlyList<ProductTagLink>> GetLinksAsync(CancellationToken cancellationToken);

    /// <summary>Adds <paramref name="tag"/>, filling in its id.</summary>
    Task AddAsync(ProductTag tag, CancellationToken cancellationToken);

    Task UpdateAsync(ProductTag tag, CancellationToken cancellationToken);

    /// <summary>Takes the tag off every product carrying it (a cascading foreign key), then deletes it.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// The product carries <paramref name="tagIds"/> and no others, in the unit of work's transaction when there is one, as
    /// the product's Save writes them. A tag deleted since it was picked is left out.
    /// </summary>
    Task SetTagsAsync(int productId, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken);

    /// <summary>
    /// Each of <paramref name="productIds"/> carries <paramref name="tagIds"/> too, beside the tags it carries already, all
    /// in one transaction: the Products list's Add Tags. A tag or product deleted since is left out.
    /// </summary>
    Task AddLinksAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken);

    /// <summary>Each of <paramref name="productIds"/> no longer carries <paramref name="tagIds"/>: the Products list's Remove Tags.</summary>
    Task RemoveLinksAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken);
}
