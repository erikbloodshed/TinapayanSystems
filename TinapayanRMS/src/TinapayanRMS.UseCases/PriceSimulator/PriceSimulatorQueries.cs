using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.UseCases.PriceSimulator;

/// <summary>What the Price Simulator reads: everything its figures are worked out from, and the scenarios saved.</summary>
public interface IPriceSimulatorQueries
{
    /// <summary>
    /// Every product as it's saved with what prices it (SavedProductReader), every raw material, every made ingredient's
    /// BOM line, every brand price, the scenarios saved, the products' tags and the Products list's folders, read side by
    /// side, off the calling thread.
    /// </summary>
    Task<PriceSimulatorRead> ReadAsync(CancellationToken cancellationToken);

    /// <summary>The scenarios saved, newest first, then by name, as the Scenarios list shows them.</summary>
    Task<IReadOnlyList<PriceScenario>> ReadScenariosAsync(CancellationToken cancellationToken);
}

/// <summary>What a load of the Price Simulator reads: the products with their details (by product id), the materials, the BOM lines, the brand prices and the scenarios.</summary>
public sealed record PriceSimulatorRead(
    IReadOnlyList<Product> Products,
    IReadOnlyDictionary<int, ProductDetail> Details,
    IReadOnlyList<RawMaterial> Materials,
    IReadOnlyList<IngredientBomLine> BomLines,
    IReadOnlyList<RawMaterialBrandPrice> BrandPrices,
    IReadOnlyList<PriceScenario> Scenarios)
{
    /// <summary>Every product tag, by name: the tag filter's choices.</summary>
    public IReadOnlyList<ProductTag> Tags { get; init; } = [];

    /// <summary>Which tags each product carries.</summary>
    public IReadOnlyList<ProductTagLink> TagLinks { get; init; } = [];

    /// <summary>The Products list's folders, which the printed report names each product's by.</summary>
    public IReadOnlyList<ProductFolder> Folders { get; init; } = [];
}

/// <inheritdoc cref="IPriceSimulatorQueries"/>
public sealed class PriceSimulatorQueries(
    IUnitOfWork unitOfWork,
    IProductRepository productRepository,
    SavedProductReader savedProducts,
    IRawMaterialRepository rawMaterialRepository,
    IIngredientBomLineRepository bomLineRepository,
    IRawMaterialBrandPriceRepository brandPriceRepository,
    IPriceScenarioRepository scenarioRepository,
    IProductTagRepository tagRepository,
    IProductFolderRepository folderRepository) : IPriceSimulatorQueries
{
    // Off the calling thread, as of one moment (IUnitOfWork.ReadSnapshotAsync): one read after another on one connection.
    // Read side by side, each in a moment of its own, a made ingredient saved between the materials and the BOM lines would
    // be in the lines alone, which repricing can't look up (MaterialCostSharesTests has the same reads fail so).
    public Task<PriceSimulatorRead> ReadAsync(CancellationToken cancellationToken) => Task.Run(
        () => unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                var products = await productRepository.GetAllAsync(cancellationToken);
                var materials = await rawMaterialRepository.GetAllAsync(cancellationToken);
                var bomLines = await bomLineRepository.GetAllAsync(cancellationToken);
                var prices = await brandPriceRepository.GetAllAsync(cancellationToken);
                var scenarios = await scenarioRepository.GetAllAsync(cancellationToken);
                var details = await savedProducts.ReadDetailsAsync([.. products.Select(p => p.Id)], cancellationToken);
                return new PriceSimulatorRead(products, details, materials, bomLines, prices, scenarios)
                {
                    Tags = await tagRepository.GetAllAsync(cancellationToken),
                    TagLinks = await tagRepository.GetLinksAsync(cancellationToken),
                    Folders = await folderRepository.GetAllAsync(cancellationToken),
                };
            },
            cancellationToken),
        cancellationToken);

    public Task<IReadOnlyList<PriceScenario>> ReadScenariosAsync(CancellationToken cancellationToken) => scenarioRepository.GetAllAsync(cancellationToken);
}
