using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.UseCases.RawMaterials;

/// <summary>
/// What a raw material makes up of each product's material cost (its ingredients and packaging for one sellable unit, at
/// buffered costs), for Raw Materials' Dependents tiles ("flour is 38% of Pandesal's cost").
/// Worked out the way the Price Simulator prices a change: every product priced with the material at no cost
/// (IngredientCostRules.Reprice, which carries it into the made and linked ingredients it's in) against as it is. Costs
/// go up with prices in step, so the difference is exactly what the material brings, however it gets there: a line, an
/// add-in, a made or linked ingredient, a packaging set, or the products a composite holds.
/// </summary>
public sealed class MaterialCostShares(
    IUnitOfWork unitOfWork,
    IProductRepository productRepository,
    IRawMaterialRepository rawMaterialRepository,
    IIngredientBomLineRepository bomLineRepository,
    SavedProductReader savedProducts)
{
    /// <summary>
    /// Each of <paramref name="productIds"/>'s share of its material cost, from 0 to 1, by product; a product it can't price
    /// is left out. Read as of one moment (IUnitOfWork.ReadSnapshotAsync): each read in a moment of its own, a made
    /// ingredient saved between the materials and the BOM lines is in the lines alone, and the repricing fails looking it up.
    /// </summary>
    public Task<IReadOnlyDictionary<int, decimal>> ReadAsync(int materialId, IReadOnlyList<int> productIds, CancellationToken cancellationToken) =>
        unitOfWork.ReadSnapshotAsync(() => ReadInOneSnapshotAsync(materialId, productIds, cancellationToken), cancellationToken);

    private async Task<IReadOnlyDictionary<int, decimal>> ReadInOneSnapshotAsync(int materialId, IReadOnlyList<int> productIds, CancellationToken cancellationToken)
    {
        var materials = (await rawMaterialRepository.GetAllAsync(cancellationToken)).ToDictionary(m => m.Id);
        if (!materials.ContainsKey(materialId) || productIds.Count == 0)
        {
            return new Dictionary<int, decimal>();
        }

        var bomLines = await bomLineRepository.GetAllAsync(cancellationToken);

        // A composite is priced with the products it holds, which needn't use the material themselves: ReadDetailsAsync
        // reads those with it, however deeply they're held.
        var products = (await productRepository.GetByIdsAsync(productIds, cancellationToken)).ToDictionary(p => p.Id);
        var details = await savedProducts.ReadDetailsAsync([.. productIds.Distinct()], cancellationToken);

        var withoutIt = IngredientCostRules.Reprice(materials, [.. bomLines], new Dictionary<int, (decimal, decimal)> { [materialId] = (0m, 0m) });
        var pricedWithoutIt = SavedProductReader.PricedAt(details, withoutIt);

        var shares = new Dictionary<int, decimal>();
        foreach (var id in productIds)
        {
            if (!products.TryGetValue(id, out var product) || !details.TryGetValue(id, out var detail))
            {
                continue;
            }

            var now = SavedProductReader.Build(product, detail, CostBasis.Buffered).Costs.Material;
            var without = SavedProductReader.Build(product, pricedWithoutIt[id], CostBasis.Buffered, withoutIt).Costs.Material;
            if (now > 0m)
            {
                shares[id] = Math.Clamp((now - without) / now, 0m, 1m);
            }
        }

        return shares;
    }
}
