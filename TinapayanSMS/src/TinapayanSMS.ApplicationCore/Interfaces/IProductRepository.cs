using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>The products the business sells.</summary>
public interface IProductRepository
{
    /// <summary>Every product, active or not, by category then name.</summary>
    Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken);

    Task<Product?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>Saves a product: refused when the code or name is another's, and over a save since. Returns its id.</summary>
    Task<int> SaveAsync(Product product, CancellationToken cancellationToken);

    /// <summary>Deletes a product on no order, with the customers' prices for it; one on an order is refused, to be made inactive.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
