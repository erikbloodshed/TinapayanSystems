using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.UseCases.Products;

/// <summary>What the Products screen reads: its load, a product and its detail as saved, and what its forms' parts show from elsewhere.</summary>
public interface IProductQueries
{
    /// <summary>
    /// Everything a load reads, side by side: the sub-assemblies <paramref name="linkedIds"/> and their lines, the packaging
    /// links of <paramref name="detailProductIds"/> (the products the open forms show) and what each of
    /// <paramref name="componentIds"/> brings to a composite, with the lists every load reads.
    /// </summary>
    Task<ProductsLoad> ReadLoadAsync(
        IReadOnlyCollection<int> detailProductIds, IReadOnlyCollection<int> linkedIds, IReadOnlyCollection<int> componentIds, CancellationToken cancellationToken);

    /// <summary>
    /// The packaging lines each of <paramref name="productIds"/> shows for one sellable unit as they're saved now, through
    /// its link, the linked set's or product's, and its bulk packaging's for one pack, through its link to a set, by
    /// product: for every open form at once, in a few queries however many there are. A product whose links come round
    /// again, which only an edit outside the app can leave, isn't among them: its form keeps the lines it shows.
    /// </summary>
    Task<IReadOnlyDictionary<int, PackagingNow>> ReadLinkedPackagingAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken);

    /// <summary>A product as saved, or null when it's gone.</summary>
    Task<Product?> ReadAsync(int productId, CancellationToken cancellationToken);

    /// <summary>The products of <paramref name="productIds"/> as saved, deleted ones included.</summary>
    Task<IReadOnlyList<Product>> ReadManyAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken);

    /// <summary>What a saved product's form shows beyond the list's copy: its recipe, packaging, costing and products (SavedProductReader).</summary>
    Task<ProductDetail> ReadDetailAsync(int productId, CancellationToken cancellationToken);

    /// <summary>What each of <paramref name="productIds"/> brings to a composite holding it, by id.</summary>
    Task<IReadOnlyDictionary<int, ComponentCosts>> ReadComponentCostsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken);

    /// <summary>Each of <paramref name="products"/> priced as saved at <paramref name="basis"/>, as Reports prices them.</summary>
    Task<IReadOnlyList<SavedProduct>> PriceAsSavedAsync(IReadOnlyList<Product> products, CostBasis basis, CancellationToken cancellationToken);

    /// <summary>Settings' costing defaults.</summary>
    Task<CostingDefaults> ReadCostingDefaultsAsync(CancellationToken cancellationToken);

    /// <summary>The product categories.</summary>
    Task<IReadOnlyList<ProductCategory>> ReadCategoriesAsync(CancellationToken cancellationToken);

    /// <summary>The list's folders, every stage's.</summary>
    Task<IReadOnlyList<ProductFolder>> ReadFoldersAsync(CancellationToken cancellationToken);

    /// <summary>Every Made category, which Make In-House Ingredient files the new ingredient in.</summary>
    Task<IReadOnlyList<RawMaterialCategory>> ReadMadeCategoriesAsync(CancellationToken cancellationToken);

    /// <summary>A sub-assembly's lines as saved, which a section linking it or copied from it shows.</summary>
    Task<IReadOnlyList<SubAssemblyLine>> ReadSubAssemblyLinesAsync(int subAssemblyId, CancellationToken cancellationToken);

    /// <summary>The sub-assemblies of <paramref name="subAssemblyIds"/> as they're saved now, and their lines, side by side.</summary>
    Task<LinkedSections> ReadLinkedSectionsAsync(IReadOnlyCollection<int> subAssemblyIds, CancellationToken cancellationToken);

    /// <summary>A packaging set's lines as saved.</summary>
    Task<IReadOnlyList<SubAssemblyPackagingLine>> ReadPackagingSetLinesAsync(int setId, CancellationToken cancellationToken);

    /// <summary>The packaging a product shows for one sellable unit as saved: its own, or through its link.</summary>
    Task<IReadOnlyList<PackagingLine>> ReadEffectivePackagingAsync(int productId, CancellationToken cancellationToken);

    /// <summary>Who else uses each standalone sub-assembly: the products linking it, and the made ingredients made from it.</summary>
    Task<SectionUsers> ReadSectionUsersAsync(CancellationToken cancellationToken);

    /// <summary>A product's versions, with the product and its detail as saved now, side by side; null when it's gone.</summary>
    Task<ProductHistory?> ReadHistoryAsync(int productId, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductQueries"/>
public sealed class ProductQueries(
    IUnitOfWork unitOfWork,
    IProductRepository productRepository,
    IProductCategoryRepository categoryRepository,
    IProductTagRepository tagRepository,
    IProductFolderRepository folderRepository,
    IProductVersionRepository versionRepository,
    IRawMaterialRepository rawMaterialRepository,
    IRawMaterialCategoryRepository rawMaterialCategoryRepository,
    ISubAssemblyRepository subAssemblyRepository,
    ISubAssemblyLineRepository subAssemblyLineRepository,
    ISubAssemblyRoleRepository subAssemblyRoleRepository,
    ICostingDefaultsRepository costingDefaultsRepository,
    IPackagingLinkRepository packagingLinkRepository,
    IPackagingLineRepository packagingLineRepository,
    IUnitOfMeasureRepository unitOfMeasureRepository,
    SavedProductReader savedProducts) : IProductQueries
{
    // As of one moment (IUnitOfWork.ReadSnapshotAsync): one read after another on one connection, in one Repeatable Read
    // transaction, so a save committing while they run is in none of them. Read side by side, each on a connection and a
    // moment of its own, a load could show a product beside sub-assembly lines from after a save. Off the calling thread, so
    // the UI thread doesn't come back between reads. It's slower than side by side was, 4.7 to 8.0 ms on the developer's PC
    // (2026-12-01); side by side as of one exported snapshot (pg_export_snapshot) was slower still, at 15 ms.
    public Task<ProductsLoad> ReadLoadAsync(
        IReadOnlyCollection<int> detailProductIds, IReadOnlyCollection<int> linkedIds, IReadOnlyCollection<int> componentIds, CancellationToken cancellationToken) =>
        Task.Run(
            () => unitOfWork.ReadSnapshotAsync(() => ReadLoadInOneSnapshotAsync(detailProductIds, linkedIds, componentIds, cancellationToken), cancellationToken),
            cancellationToken);

    private async Task<ProductsLoad> ReadLoadInOneSnapshotAsync(
        IReadOnlyCollection<int> detailProductIds, IReadOnlyCollection<int> linkedIds, IReadOnlyCollection<int> componentIds, CancellationToken cancellationToken)
    {
        var roles = await subAssemblyRoleRepository.GetAllAsync(cancellationToken);
        var categories = await categoryRepository.GetAllAsync(cancellationToken);
        var folders = await folderRepository.GetAllAsync(cancellationToken);
        var rawMaterials = await rawMaterialRepository.GetAllAsync(cancellationToken);
        var products = await productRepository.GetAllAsync(cancellationToken);
        var deleted = await productRepository.GetDeletedAsync(cancellationToken);
        var linkable = await subAssemblyRepository.GetLinkableAsync(cancellationToken);
        var standalone = await subAssemblyRepository.GetStandaloneAsync(cancellationToken);
        var costingDefaults = await costingDefaultsRepository.GetAsync(cancellationToken);
        var linkedSubAssemblies = await subAssemblyRepository.GetByIdsAsync(linkedIds, cancellationToken);
        var linkedLines = await subAssemblyLineRepository.GetForSubAssembliesAsync(linkedIds, cancellationToken);

        // Every open form's packaging link in one query, however many tabs are open.
        IReadOnlyList<PackagingLink> packagingLinks = detailProductIds.Count == 0
            ? []
            : await packagingLinkRepository.GetForProductsAsync(detailProductIds, cancellationToken);
        var componentLinks = await productRepository.GetAllComponentsAsync(cancellationToken);
        var componentCosts = await savedProducts.ReadComponentCostsAsync(componentIds, cancellationToken);
        var tags = await tagRepository.GetAllAsync(cancellationToken);
        var tagLinks = await tagRepository.GetLinksAsync(cancellationToken);
        var unitsOfMeasure = await unitOfMeasureRepository.GetAllAsync(cancellationToken);

        return new ProductsLoad(
            Roles: roles,
            Categories: categories,
            Folders: folders,
            RawMaterials: rawMaterials,
            Products: products,
            DeletedProducts: deleted,
            Linkable: linkable,
            PackagingSets: [.. standalone.Where(s => s.Role?.IsPackaging == true)],
            CostingDefaults: costingDefaults,
            LinkedSubAssemblies: linkedSubAssemblies,
            LinkedLines: linkedLines,
            PackagingLinks: packagingLinks.Where(link => !link.IsBulk).ToDictionary(link => link.ProductId),
            ComponentLinks: componentLinks,
            ComponentCosts: componentCosts)
        {
            BulkPackagingLinks = packagingLinks.Where(link => link.IsBulk).ToDictionary(link => link.ProductId),
            Tags = tags,
            TagLinks = tagLinks,
            UnitsOfMeasure = unitsOfMeasure,
        };
    }

    public async Task<IReadOnlyDictionary<int, PackagingNow>> ReadLinkedPackagingAsync(
        IReadOnlyCollection<int> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return new Dictionary<int, PackagingNow>();
        }

        var effective = await packagingLineRepository.GetEffectiveForProductsAsync(productIds, cancellationToken);
        return effective.Lines
            .Where(lines => !effective.LinkedRoundInALoop.Contains(lines.Key))
            .ToDictionary(lines => lines.Key, lines => new PackagingNow(lines.Value, effective.Bulk.GetValueOrDefault(lines.Key, [])));
    }

    public Task<Product?> ReadAsync(int productId, CancellationToken cancellationToken) => productRepository.GetByIdAsync(productId, cancellationToken);

    public Task<IReadOnlyList<Product>> ReadManyAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken) =>
        productRepository.GetByIdsAsync(productIds, cancellationToken);

    public Task<ProductDetail> ReadDetailAsync(int productId, CancellationToken cancellationToken) => savedProducts.ReadDetailAsync(productId, cancellationToken);

    public Task<IReadOnlyDictionary<int, ComponentCosts>> ReadComponentCostsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken) =>
        savedProducts.ReadComponentCostsAsync(productIds, cancellationToken);

    public Task<IReadOnlyList<SavedProduct>> PriceAsSavedAsync(IReadOnlyList<Product> products, CostBasis basis, CancellationToken cancellationToken) =>
        savedProducts.ReadAllAsync(products, basis, cancellationToken);

    public Task<CostingDefaults> ReadCostingDefaultsAsync(CancellationToken cancellationToken) => costingDefaultsRepository.GetAsync(cancellationToken);

    public Task<IReadOnlyList<ProductCategory>> ReadCategoriesAsync(CancellationToken cancellationToken) => categoryRepository.GetAllAsync(cancellationToken);

    public Task<IReadOnlyList<ProductFolder>> ReadFoldersAsync(CancellationToken cancellationToken) => folderRepository.GetAllAsync(cancellationToken);

    public async Task<IReadOnlyList<RawMaterialCategory>> ReadMadeCategoriesAsync(CancellationToken cancellationToken) =>
        [.. (await rawMaterialCategoryRepository.GetAllAsync(cancellationToken)).Where(c => c.Type == RawMaterialCategoryType.Made)];

    public Task<IReadOnlyList<SubAssemblyLine>> ReadSubAssemblyLinesAsync(int subAssemblyId, CancellationToken cancellationToken) =>
        subAssemblyLineRepository.GetForSubAssembliesAsync([subAssemblyId], cancellationToken);

    // As of one moment (IUnitOfWork.ReadSnapshotAsync), off the calling thread: the sub-assemblies and their lines agree.
    public Task<LinkedSections> ReadLinkedSectionsAsync(IReadOnlyCollection<int> subAssemblyIds, CancellationToken cancellationToken) =>
        Task.Run(
            () => unitOfWork.ReadSnapshotAsync(
                async () => new LinkedSections(
                    await subAssemblyRepository.GetByIdsAsync(subAssemblyIds, cancellationToken),
                    await subAssemblyLineRepository.GetForSubAssembliesAsync(subAssemblyIds, cancellationToken)),
                cancellationToken),
            cancellationToken);

    public Task<IReadOnlyList<SubAssemblyPackagingLine>> ReadPackagingSetLinesAsync(int setId, CancellationToken cancellationToken) =>
        subAssemblyRepository.GetPackagingLinesAsync(setId, cancellationToken);

    public Task<IReadOnlyList<PackagingLine>> ReadEffectivePackagingAsync(int productId, CancellationToken cancellationToken) =>
        packagingLineRepository.GetEffectiveForProductAsync(productId, cancellationToken);

    public Task<SectionUsers> ReadSectionUsersAsync(CancellationToken cancellationToken) =>
        unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                var linkedBy = await subAssemblyRepository.GetStandaloneLinkedByAsync(cancellationToken);
                var madeFrom = await subAssemblyRepository.GetMadeIngredientsBySubAssemblyAsync(cancellationToken);
                return new SectionUsers(linkedBy, madeFrom);
            },
            cancellationToken);

    // As of one moment (IUnitOfWork.ReadSnapshotAsync), off the calling thread: the versions, and the product as it is now.
    public Task<ProductHistory?> ReadHistoryAsync(int productId, CancellationToken cancellationToken) =>
        Task.Run(
            () => unitOfWork.ReadSnapshotAsync(
                async () =>
                {
                    var versions = await versionRepository.GetForProductAsync(productId, cancellationToken);
                    return await productRepository.GetByIdAsync(productId, cancellationToken) is { } product
                        ? new ProductHistory(product, await savedProducts.ReadDetailAsync(productId, cancellationToken), versions)
                        : null;
                },
                cancellationToken),
            cancellationToken);
}
