using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>The saved batches (<see cref="ProductionBatch"/>, ProductionBatchRules), Batches' Saved tab's list.</summary>
public interface IProductionBatchRepository
{
    /// <summary>Every saved batch, by name, each with its members in order.</summary>
    Task<IReadOnlyList<ProductionBatch>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves <paramref name="batch"/>, a new one (Id 0) or one saved before, its name trimmed and its members (each a
    /// product or a made ingredient, in their order) in place of the ones it had; stamps its UpdatedAt and fills in its id.
    /// Refused, writing nothing, when ProductionBatchRules refuses it; when its sub-recipe is gone, a packaging set, or not
    /// the one it was saved with; when another batch has its name; when a member doesn't use the sub-recipe (a deleted
    /// product doesn't), or is in another saved batch of it; and, as a <see cref="Rules.SavedSinceException"/>, when it's been
    /// saved since <paramref name="openedSavedAt"/> (SavedVersionRules; null isn't checked).
    /// </summary>
    Task SaveAsync(ProductionBatch batch, DateTime? openedSavedAt, CancellationToken cancellationToken);

    /// <summary>Deletes the batch and its members. One already gone is left alone.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
