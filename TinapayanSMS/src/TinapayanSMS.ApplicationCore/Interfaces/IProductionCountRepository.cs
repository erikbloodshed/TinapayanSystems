using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>What's been made for each day's orders (the Reports screen's Production report).</summary>
public interface IProductionCountRepository
{
    /// <summary>The counts for the days <paramref name="from"/> to <paramref name="to"/>.</summary>
    Task<IReadOnlyList<ProductionCount>> GetBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Sets how much of <paramref name="productId"/>, in <paramref name="unit"/>, has been made for <paramref name="day"/>'s
    /// orders: the count is added, or changed. <paramref name="readVersion"/> is the version it was read at, null for none
    /// then; a count changed or added on another PC since is refused (SavedSinceException), naming
    /// <paramref name="name"/>. Returns the count as saved.
    /// </summary>
    Task<ProductionCount> SetAsync(DateOnly day, int productId, string unit, decimal produced, uint? readVersion, string name, CancellationToken cancellationToken);
}
