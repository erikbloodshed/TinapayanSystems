using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The batches saved by name on the Batches screen, each with the products sharing it.</summary>
public interface ISavedBatchRepository
{
    /// <summary>Every saved batch with its products, by name.</summary>
    Task<IReadOnlyList<SavedBatch>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds (Id 0) or updates a saved batch after SavedBatchRules' checks, its products in place of what it had. Refused with
    /// a SavedSinceException when it's been saved since its Version; refused too over another batch of that name, or a
    /// product another saved batch of the mix holds. A saved batch's mix is the one it was made with. Returns its id.
    /// </summary>
    Task<int> SaveAsync(SavedBatch batch, CancellationToken cancellationToken);

    /// <summary>Deletes a saved batch and its products.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
