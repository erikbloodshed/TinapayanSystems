namespace TinapayanPreweigh.ApplicationCore.Rms;

/// <summary>
/// The recipes, read from TinapayanRMS's Recipe API at the address Settings gives (RmsSettings). Each call reads the
/// settings again, so a new address takes effect at once. A call that can't reach it throws RmsUnavailableException; one
/// RMS refuses throws a BusinessRuleException with RMS's own message.
/// </summary>
public interface IRmsRecipeSource
{
    Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsMix>> GetMixesAsync(CancellationToken cancellationToken);

    Task<RmsMixDetail> GetMixAsync(int id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsSavedPlan>> GetPlansAsync(CancellationToken cancellationToken);

    /// <summary>The mixes, in their batches, and the made ingredients to prepare, for these products, as RMS plans them.</summary>
    Task<RmsPlanResult> PlanAsync(IReadOnlyList<RmsPlanOrder> orders, bool halfBatches, CancellationToken cancellationToken);
}
