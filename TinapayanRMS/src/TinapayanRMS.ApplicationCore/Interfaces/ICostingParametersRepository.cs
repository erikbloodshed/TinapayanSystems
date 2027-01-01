using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

public interface ICostingParametersRepository
{
    /// <summary>Null until the business owner has entered costing parameters for this product.</summary>
    Task<CostingParameters?> GetForProductAsync(int productId, CancellationToken cancellationToken);

    /// <summary>GetForProductAsync for several products at once, in one query: the rows there are, one at most for each.</summary>
    Task<IReadOnlyList<CostingParameters>> GetForProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken);

    /// <summary>Adds or updates the product's one CostingParameters row (a 1-to-1 settings record, not a list).</summary>
    Task SetAsync(
        int productId, decimal laborPercent, decimal overheadPercent, decimal administrativePercent, decimal markupPercent, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="SetAsync"/> for several products at once, the same percentages for each, in one read and one save however
    /// many there are: the Products list's Apply Costing Defaults.
    /// </summary>
    Task SetForProductsAsync(
        IReadOnlyCollection<int> productIds,
        decimal laborPercent,
        decimal overheadPercent,
        decimal administrativePercent,
        decimal markupPercent,
        CancellationToken cancellationToken);
}
