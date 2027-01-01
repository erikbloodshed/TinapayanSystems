using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.UseCases.Reports;

/// <summary>What the Reports screen reads: what its tables are worked out from, and the product versions Margin Erosion compares with.</summary>
public interface IReportQueries
{
    /// <summary>
    /// Every product as it's saved with what prices it (SavedProductReader), every raw material, every price history entry,
    /// every made ingredient's BOM line and the Products list's folders, read side by side, off the calling thread.
    /// </summary>
    Task<ReportsRead> ReadAsync(CancellationToken cancellationToken);

    /// <summary>Each product's latest version saved by <paramref name="asOf"/>; a product with none then has none here.</summary>
    Task<IReadOnlyList<ProductVersion>> ReadVersionsAsOfAsync(DateTime asOf, CancellationToken cancellationToken);
}

/// <summary>
/// What a visit to Reports reads: the products with their details (by product id), the materials, their price history,
/// the BOM lines and the Products list's folders.
/// </summary>
public sealed record ReportsRead(
    IReadOnlyList<Product> Products,
    IReadOnlyDictionary<int, ProductDetail> Details,
    IReadOnlyList<RawMaterial> Materials,
    IReadOnlyList<RawMaterialPriceHistory> PriceHistory,
    IReadOnlyList<IngredientBomLine> BomLines,
    IReadOnlyList<ProductFolder> Folders);

/// <inheritdoc cref="IReportQueries"/>
public sealed class ReportQueries(
    IUnitOfWork unitOfWork,
    IProductRepository productRepository,
    SavedProductReader savedProducts,
    IRawMaterialRepository rawMaterialRepository,
    IRawMaterialPriceHistoryRepository priceHistoryRepository,
    IIngredientBomLineRepository bomLineRepository,
    IProductFolderRepository folderRepository,
    IProductVersionRepository versionRepository) : IReportQueries
{
    // Off the calling thread, as the screens read their details: the products and their details in the same dozen or so
    // queries however many there are. As of one moment (IUnitOfWork.ReadSnapshotAsync), one read after another on one
    // connection, so a product's figures and the materials beside them agree whatever's saved meanwhile.
    public Task<ReportsRead> ReadAsync(CancellationToken cancellationToken) => Task.Run(
        () => unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                var products = await productRepository.GetAllAsync(cancellationToken);
                var details = await savedProducts.ReadDetailsAsync([.. products.Select(p => p.Id)], cancellationToken);
                return new ReportsRead(
                    products,
                    details,
                    await rawMaterialRepository.GetAllAsync(cancellationToken),
                    await priceHistoryRepository.GetAllAsync(cancellationToken),
                    await bomLineRepository.GetAllAsync(cancellationToken),
                    await folderRepository.GetAllAsync(cancellationToken));
            },
            cancellationToken),
        cancellationToken);

    public Task<IReadOnlyList<ProductVersion>> ReadVersionsAsOfAsync(DateTime asOf, CancellationToken cancellationToken) =>
        Task.Run(() => versionRepository.GetLatestAsOfAsync(asOf, cancellationToken), cancellationToken);
}
