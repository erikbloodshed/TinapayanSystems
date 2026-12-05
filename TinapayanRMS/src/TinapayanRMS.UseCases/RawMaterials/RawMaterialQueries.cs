using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.UseCases.RawMaterials;

/// <summary>What the Raw Materials screen reads.</summary>
public interface IRawMaterialQueries
{
    /// <summary>
    /// The categories, units of measure, materials, costing defaults and standalone sub-recipes, and the products using
    /// each of <paramref name="dependentsFor"/>, read side by side.
    /// </summary>
    Task<RawMaterialsCatalog> ReadCatalogAsync(IReadOnlyCollection<int> dependentsFor, CancellationToken cancellationToken);

    /// <summary>What <paramref name="material"/> shows beyond the list's copy: a purchased one's prices, a made one's BOM, and the products using it.</summary>
    Task<RawMaterialDetail> ReadDetailAsync(RawMaterial material, CancellationToken cancellationToken);

    /// <summary>A material as saved, or null when it's gone.</summary>
    Task<RawMaterial?> ReadAsync(int rawMaterialId, CancellationToken cancellationToken);

    /// <summary>A purchased material's price history, newest first.</summary>
    Task<IReadOnlyList<RawMaterialPriceHistory>> ReadPriceHistoryAsync(int rawMaterialId, CancellationToken cancellationToken);

    /// <summary>A sub-recipe's lines as saved, which a made ingredient made from it shows.</summary>
    Task<IReadOnlyList<SubRecipeLine>> ReadSubRecipeLinesAsync(int subRecipeId, CancellationToken cancellationToken);

    /// <summary>
    /// What the material makes up of each of <paramref name="productIds"/>' material cost, from 0 to 1 (MaterialCostShares);
    /// null where nothing works the shares out.
    /// </summary>
    Task<IReadOnlyDictionary<int, decimal>?> ReadCostSharesAsync(int rawMaterialId, IReadOnlyList<int> productIds, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IRawMaterialQueries"/>
/// <param name="costShares">What the Dependents tiles' shares are worked out by; none, and they aren't.</param>
public sealed class RawMaterialQueries(
    IUnitOfWork unitOfWork,
    IRawMaterialRepository rawMaterialRepository,
    IRawMaterialPriceHistoryRepository priceHistoryRepository,
    IRawMaterialBrandPriceRepository brandPriceRepository,
    IIngredientBomLineRepository bomLineRepository,
    ISubRecipeRepository subRecipeRepository,
    ISubRecipeLineRepository subRecipeLineRepository,
    IRawMaterialCategoryRepository categoryRepository,
    IUnitOfMeasureRepository unitOfMeasureRepository,
    ICostingDefaultsRepository costingDefaultsRepository,
    ISupplierRepository supplierRepository,
    IKitRepository kitRepository,
    MaterialCostShares? costShares = null) : IRawMaterialQueries
{
    // As of one moment (IUnitOfWork.ReadSnapshotAsync): one read after another on one connection, so a save committing while
    // they run is in none of them, where read side by side each had a moment of its own. RawMaterialsState runs it off the
    // UI thread.
    public Task<RawMaterialsCatalog> ReadCatalogAsync(IReadOnlyCollection<int> dependentsFor, CancellationToken cancellationToken) =>
        unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                var categories = await categoryRepository.GetAllAsync(cancellationToken);
                var units = await unitOfMeasureRepository.GetAllAsync(cancellationToken);
                var rawMaterials = await rawMaterialRepository.GetAllAsync(cancellationToken);
                var costingDefaults = await costingDefaultsRepository.GetAsync(cancellationToken);
                var subRecipes = await subRecipeRepository.GetStandaloneAsync(cancellationToken);
                var suppliers = await supplierRepository.GetAllAsync(cancellationToken);
                Dictionary<int, IReadOnlyList<LinkingProduct>> dependents = [];
                foreach (var id in dependentsFor.Distinct())
                {
                    dependents[id] = await rawMaterialRepository.GetDependentsAsync(id, cancellationToken);
                }

                return new RawMaterialsCatalog(categories, units, rawMaterials, costingDefaults, subRecipes, suppliers, dependents)
                {
                    Kits = await kitRepository.GetAllAsync(cancellationToken),
                };
            },
            cancellationToken);

    // One read after another, as of one moment (IUnitOfWork.ReadSnapshotAsync).
    public Task<RawMaterialDetail> ReadDetailAsync(RawMaterial material, CancellationToken cancellationToken) =>
        unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                // A purchased material has prices, a made one a BOM, and a linked one neither; any of them can be used by products.
                var dependents = await rawMaterialRepository.GetDependentsAsync(material.Id, cancellationToken);
                return material.Source switch
                {
                    RawMaterialSource.Purchased => new RawMaterialDetail(
                        await priceHistoryRepository.GetForRawMaterialAsync(material.Id, cancellationToken),
                        await brandPriceRepository.GetForRawMaterialAsync(material.Id, cancellationToken),
                        [],
                        dependents),
                    RawMaterialSource.Made => new RawMaterialDetail([], [], await bomLineRepository.GetForIngredientAsync(material.Id, cancellationToken), dependents),
                    _ => RawMaterialDetail.None with { Dependents = dependents },
                };
            },
            cancellationToken);

    public Task<RawMaterial?> ReadAsync(int rawMaterialId, CancellationToken cancellationToken) =>
        rawMaterialRepository.GetByIdAsync(rawMaterialId, cancellationToken);

    public Task<IReadOnlyList<RawMaterialPriceHistory>> ReadPriceHistoryAsync(int rawMaterialId, CancellationToken cancellationToken) =>
        priceHistoryRepository.GetForRawMaterialAsync(rawMaterialId, cancellationToken);

    public Task<IReadOnlyList<SubRecipeLine>> ReadSubRecipeLinesAsync(int subRecipeId, CancellationToken cancellationToken) =>
        subRecipeLineRepository.GetForSubRecipesAsync([subRecipeId], cancellationToken);

    public async Task<IReadOnlyDictionary<int, decimal>?> ReadCostSharesAsync(int rawMaterialId, IReadOnlyList<int> productIds, CancellationToken cancellationToken) =>
        costShares is null ? null : await costShares.ReadAsync(rawMaterialId, productIds, cancellationToken);
}
