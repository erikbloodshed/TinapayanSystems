using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Batches;

/// <summary>What the Batches screen reads: every batch the products in use and the made ingredients make, and the kits.</summary>
public interface IBatchQueries
{
    /// <summary>
    /// The batches (BatchRules.Group) of every product in use, a composite's own sections included (not the products it
    /// holds, whose batches are their own), and of every made ingredient made from a sub-recipe, with its add-ins; and the kits, in their order. As of one moment, off
    /// the calling thread. Nothing is priced.
    /// </summary>
    Task<BatchesRead> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>The batches, in the order a list shows them, and the kits in theirs.</summary>
public sealed record BatchesRead(IReadOnlyList<Batch> Batches, IReadOnlyList<Kit> Kits);

/// <inheritdoc cref="IBatchQueries"/>
public sealed class BatchQueries(IUnitOfWork unitOfWork, BatchReader reader) : IBatchQueries
{
    /// <summary>How a made ingredient is named among what uses a batch.</summary>
    public const string MadeIngredientSuffix = BatchReader.MadeIngredientSuffix;

    public Task<BatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.Run(
        () => unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                var parts = await reader.ReadAsync([], cancellationToken);
                return new BatchesRead(BatchRules.Group(parts.Sources, parts.Uses, parts.Kits), parts.Kits);
            },
            cancellationToken),
        cancellationToken);
}
