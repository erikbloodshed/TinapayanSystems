namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// A product carrying a tag: one per product and tag. Deleting the tag takes it off its products; deleting a product for
/// good takes its links with it. Written with the product's Save (IProductTagRepository.SetTagsAsync).
/// </summary>
public sealed class ProductTagLink
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public int TagId { get; set; }

    public ProductTag? Tag { get; set; }
}
