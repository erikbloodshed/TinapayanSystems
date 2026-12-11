using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The stores' standing (recurring) replenishment orders, and making the register's orders from them.</summary>
public interface IStandingOrderRepository
{
    /// <summary>Every standing order with its lines, by name.</summary>
    Task<IReadOnlyList<StandingOrder>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds (Id 0) or updates a standing order after StandingOrderRules' checks, refused with a SavedSinceException when
    /// it's been saved since its Version. Returns its id.
    /// </summary>
    Task<int> SaveAsync(StandingOrder standing, CancellationToken cancellationToken);

    /// <summary>Deletes a standing order. The orders it made stay in the register.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a received order for each date from <paramref name="from"/> to <paramref name="to"/> each active standing
    /// order is for (StandingOrderRules.DatesToMake), skipping those it has made already, all in one transaction. Returns
    /// how many it made.
    /// </summary>
    Task<int> GenerateAsync(DateOnly from, DateOnly to, DateTime receivedAt, CancellationToken cancellationToken);
}
