using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>The customers and their own prices.</summary>
public interface ICustomerRepository
{
    /// <summary>Every customer, active or not, by name, without their prices.</summary>
    Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>A customer with their prices; null when there's none by that id.</summary>
    Task<Customer?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>A customer's own prices, a product's each.</summary>
    Task<IReadOnlyList<CustomerPrice>> GetPricesAsync(int customerId, CancellationToken cancellationToken);

    /// <summary>Every customer's own prices: what a sales order prices its lines from as its customer is picked.</summary>
    Task<IReadOnlyList<CustomerPrice>> GetAllPricesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves a customer with their prices, which replace what was saved: refused when the code or name is another's, and
    /// over a save since the form opened it (its Version). Returns its id.
    /// </summary>
    Task<int> SaveAsync(Customer customer, CancellationToken cancellationToken);

    /// <summary>Deletes a customer with no orders; one with orders is refused, to be made inactive instead.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
