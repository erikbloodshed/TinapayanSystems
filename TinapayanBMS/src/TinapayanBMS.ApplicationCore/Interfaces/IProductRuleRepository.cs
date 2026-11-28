using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>What Production asks of an order for each product (the Products screen): notice, capacity, QA's limits.</summary>
public interface IProductRuleRepository
{
    /// <summary>Every product's rule, each with its Version.</summary>
    Task<IReadOnlyList<ProductRule>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves a product's rule after ProductRuleRules' checks. <paramref name="openedVersion"/> is the version the form
    /// opened, null when the product had no rule then: the save is refused with a SavedSinceException when the rule has
    /// been saved (or made, or cleared) since.
    /// </summary>
    Task SaveAsync(ProductRule rule, uint? openedVersion, CancellationToken cancellationToken);
}
