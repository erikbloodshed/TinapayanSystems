using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// Which tags each product carries, as a load read them (ProductsState.TagIndex): the forms' Tags boxes start from it, and
/// the list's tag filter goes by it. Never changed: a load that reads other links makes another, which the filter takes as
/// a change.
/// </summary>
public sealed class ProductTagIndex
{
    private readonly IReadOnlyDictionary<int, int[]> _byProduct;

    private ProductTagIndex(IReadOnlyDictionary<int, int[]> byProduct) => _byProduct = byProduct;

    /// <summary>No product carries a tag: before the first load.</summary>
    public static ProductTagIndex Empty { get; } = new(new Dictionary<int, int[]>());

    /// <summary>The index of <paramref name="links"/>.</summary>
    public static ProductTagIndex From(IEnumerable<ProductTagLink> links) =>
        new(links.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Select(l => l.TagId).Distinct().Order().ToArray()));

    /// <summary>The tags <paramref name="productId"/> carries, by id in order; none for a product with none, or a new one.</summary>
    public IReadOnlyList<int> Of(int productId) => _byProduct.GetValueOrDefault(productId) ?? [];

    /// <summary>Each product's tags' names among <paramref name="tags"/>, by product: what the list's tag search looks in.</summary>
    public IReadOnlyDictionary<int, string[]> NamesByProduct(IEnumerable<ProductTag> tags)
    {
        var names = tags.ToDictionary(t => t.Id, t => t.Name);
        return _byProduct.ToDictionary(p => p.Key, p => p.Value.Select(id => names.GetValueOrDefault(id)).OfType<string>().ToArray());
    }

    /// <summary>Whether <paramref name="other"/> has the same products carrying the same tags.</summary>
    public bool HasSameLinksAs(ProductTagIndex other) =>
        _byProduct.Count == other._byProduct.Count
        && _byProduct.All(entry => other._byProduct.TryGetValue(entry.Key, out var tags) && tags.SequenceEqual(entry.Value));
}
