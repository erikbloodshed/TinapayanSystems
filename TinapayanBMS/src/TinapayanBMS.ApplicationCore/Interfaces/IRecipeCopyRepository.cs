using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>
/// The copy of TinapayanRMS's recipes and ingredients in this database, which every screen reads, so they work with RMS
/// off. Its reads give the Recipe API's own records, as RMS gave them at the last sync (RmsSync); before the first
/// sync they're empty.
/// </summary>
public interface IRecipeCopyRepository
{
    Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken);

    /// <summary>The mixes by role, in the roles' order, then by name.</summary>
    Task<IReadOnlyList<RmsMix>> GetMixesAsync(CancellationToken cancellationToken);

    /// <summary>A mix and its lines in the recipe's order; refused when the copy no longer has it.</summary>
    Task<RmsMixDetail> GetMixAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// What the products and made ingredients put on top of a mix, its add-ins: each ingredient once, in the order they
    /// first come (the products by name, then the made ingredients), with who puts it in and at what grams a batch. What
    /// the Mixes screen puts in a group as a whole.
    /// </summary>
    Task<IReadOnlyList<MixAddIn>> GetMixAddInsAsync(int subAssemblyId, CancellationToken cancellationToken);

    /// <summary>The products by name.</summary>
    Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken);

    /// <summary>The products, their recipes, the ingredients and the made ones' BOMs, in the plan's terms, read at once.</summary>
    Task<PlanningData> GetPlanningDataAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Each mix's recipe fingerprint (MixFingerprints.Of its lines), by RMS's id: how Packs tells a mix has changed since a
    /// pack was weighed.
    /// </summary>
    Task<IReadOnlyDictionary<int, string>> GetMixFingerprintsAsync(CancellationToken cancellationToken);

    /// <summary>When the last sync went through and what it copied; null before the first.</summary>
    Task<RecipeSync?> GetLastSyncAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the copy with <paramref name="copy"/>, in one transaction. Two PCs syncing at once take turns. Packs, group
    /// assignments and saved plans are left as they are.
    /// </summary>
    Task<RecipeSync> ReplaceAsync(RmsRecipeCopy copy, DateTime syncedAt, CancellationToken cancellationToken);
}

/// <summary>An ingredient put on top of a mix: an add-in of the products whose section is the mix, or of a made ingredient's BOM.</summary>
/// <param name="Uses">Who puts it in, by name, and at what grams a batch of the mix.</param>
public sealed record MixAddIn(int IngredientId, string Ingredient, IReadOnlyList<AddInUse> Uses);

/// <summary>A product or made ingredient putting an add-in on a mix, and its grams a batch.</summary>
public sealed record AddInUse(string By, decimal Grams);
