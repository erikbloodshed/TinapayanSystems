using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The stores whose orders reach Production through the Main Store (Settings → Stores).</summary>
public interface IStoreRepository
{
    /// <summary>Every store, active or not, by name.</summary>
    Task<IReadOnlyList<Store>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds (Id 0) or updates a store after StoreRules' checks, refused when another store has its name or, for an
    /// update, with a SavedSinceException when it's been saved since its Version. Returns its id.
    /// </summary>
    Task<int> SaveAsync(Store store, CancellationToken cancellationToken);

    /// <summary>Deletes a store. Refused while an order or a standing order is from it: untick Active instead.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
