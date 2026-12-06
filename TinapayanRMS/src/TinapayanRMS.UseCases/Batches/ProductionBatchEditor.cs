using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Batches;

/// <summary>What Batches' Saved tab writes: a saved batch, and its deletion.</summary>
public interface IProductionBatchEditor
{
    /// <summary>
    /// Saves <paramref name="batch"/>, new or saved before, as IProductionBatchRepository.SaveAsync does, refused as it
    /// refuses (a save since among them, for one the tab opened saved). Returns its id.
    /// </summary>
    Task<int> SaveAsync(ProductionBatchDraft batch, CancellationToken cancellationToken);

    /// <summary>Deletes the saved batch <paramref name="id"/>; one already gone is left alone.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// A saved batch as the Saved tab's form sends it: 0 for a new one, its name, recipe and multiplier, and its members in
/// order, each a product or a made ingredient.
/// </summary>
/// <param name="OpenedSavedAt">When the batch the form opened had last been saved (null for a new one, and never-saved for one with no time).</param>
public sealed record ProductionBatchDraft(int Id, string Name, int SubRecipeId, decimal Multiplier, IReadOnlyList<RecordRef> Members, DateTime? OpenedSavedAt);

/// <inheritdoc cref="IProductionBatchEditor"/>
public sealed class ProductionBatchEditor(IProductionBatchRepository repository) : IProductionBatchEditor
{
    public async Task<int> SaveAsync(ProductionBatchDraft batch, CancellationToken cancellationToken)
    {
        var entity = new ProductionBatch
        {
            Id = batch.Id,
            Name = batch.Name,
            SubRecipeId = batch.SubRecipeId,
            Multiplier = batch.Multiplier,
            Members =
            [
                .. batch.Members.Select(m => m.Kind == RecordKind.Products
                    ? new ProductionBatchMember { ProductId = m.Id }
                    : new ProductionBatchMember { MadeIngredientId = m.Id }),
            ],
        };
        await repository.SaveAsync(entity, batch.Id == 0 ? null : SavedVersionRules.OpenedAs(batch.OpenedSavedAt), cancellationToken);
        return entity.Id;
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken) => repository.DeleteAsync(id, cancellationToken);
}
