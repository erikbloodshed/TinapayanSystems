using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>
/// The product categories, each with the code format its new products' codes follow: Settings → Product Categories' table
/// (<see cref="ILookupTableEditor{TItem}"/>), whose Save renames a renamed category's products with it and leaves a
/// deleted one's uncategorized; and a product form's Category picker, which adds a category typed into it.
/// </summary>
public interface IProductCategoryRepository : ILookupTableEditor<ProductCategory>
{
    /// <summary>Adds <paramref name="category"/>, refused when one has its name in any case. Returns it as saved, with its id.</summary>
    Task<ProductCategory> AddAsync(ProductCategory category, CancellationToken cancellationToken);
}
