using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.UseCases.Products;

/// <summary>
/// Everything the Products view's LoadCommand reads, as <see cref="IProductQueries.ReadLoadAsync"/> reads it, for the view
/// to merge into its lists and every open form (ProductsState.LoadAsync).
/// </summary>
/// <param name="PackagingSets">The packaging sets: the standalone sub-recipes whose role is a packaging one.</param>
/// <param name="LinkedSubRecipes">The sub-recipes the open forms' saved sections are, as they're saved now.</param>
/// <param name="LinkedLines">Those sub-recipes' lines.</param>
/// <param name="PackagingLinks">The open products' packaging links for each piece as saved, by product; one with none isn't there.</param>
/// <param name="ComponentLinks">Every composite's products, which the Products table's lines point at.</param>
/// <param name="ComponentCosts">What each product the open composites hold brings, by id.</param>
public sealed record ProductsLoad(
    IReadOnlyList<SubRecipeRole> Roles,
    IReadOnlyList<ProductCategory> Categories,
    IReadOnlyList<ProductFolder> Folders,
    IReadOnlyList<RawMaterial> RawMaterials,
    IReadOnlyList<Product> Products,
    IReadOnlyList<Product> DeletedProducts,
    IReadOnlyList<SubRecipe> Linkable,
    IReadOnlyList<SubRecipe> PackagingSets,
    CostingDefaults CostingDefaults,
    IReadOnlyList<SubRecipe> LinkedSubRecipes,
    IReadOnlyList<SubRecipeLine> LinkedLines,
    IReadOnlyDictionary<int, PackagingLink> PackagingLinks,
    IReadOnlyList<ProductComponent> ComponentLinks,
    IReadOnlyDictionary<int, ComponentCosts> ComponentCosts)
{
    /// <summary>The open products' bulk packaging links as saved (PackagingLink.IsBulk), by product; one with none isn't there.</summary>
    public IReadOnlyDictionary<int, PackagingLink> BulkPackagingLinks { get; init; } = new Dictionary<int, PackagingLink>();

    /// <summary>Every product tag, by name.</summary>
    public IReadOnlyList<ProductTag> Tags { get; init; } = [];

    /// <summary>Which tags each product carries, deleted products' included.</summary>
    public IReadOnlyList<ProductTagLink> TagLinks { get; init; } = [];

    /// <summary>The shop's Units of Measure, whose standard units a packaging line can be typed in (PricedPackagingLine.UnitChoices).</summary>
    public IReadOnlyList<UnitOfMeasure> UnitsOfMeasure { get; init; } = [];

    /// <summary>The kits, in their order, which a recipe line's Kit column offers.</summary>
    public IReadOnlyList<Kit> Kits { get; init; } = [];
}

/// <summary>
/// A product's packaging as it shows now, read through its links: its lines for each piece, and its bulk packaging's for one
/// pack. What the Products view reads again for a form showing linked packaging as saved (IProductQueries.ReadLinkedPackagingAsync).
/// </summary>
public sealed record PackagingNow(IReadOnlyList<PackagingLine> Lines, IReadOnlyList<PackagingLine> BulkLines);

/// <summary>A product's versions for its History tab, with the product as it's saved now, which each is compared with.</summary>
public sealed record ProductHistory(Product Product, ProductDetail Detail, IReadOnlyList<ProductVersion> Versions);

/// <summary>Sub-recipes as they're saved now, with their lines.</summary>
public sealed record LinkedSections(IReadOnlyList<SubRecipe> SubRecipes, IReadOnlyList<SubRecipeLine> Lines);

/// <summary>
/// Who else uses the standalone sub-recipes, by sub-recipe: the products linking each, and the made ingredients made
/// from each. What a Save changing a linked section's lines asks about.
/// </summary>
public sealed record SectionUsers(
    IReadOnlyDictionary<int, IReadOnlyList<LinkingProduct>> LinkedBy,
    IReadOnlyDictionary<int, IReadOnlyList<MadeIngredientUse>> MadeFrom);

/// <summary>
/// A product's Save: the product, and what of the rest the form changed (null where it didn't), written all or nothing with
/// its versions (VersionedSaves.SaveProductAsync).
/// </summary>
/// <param name="Costing">The product's costing, checked as the product is; saved only when <paramref name="CostingChanged"/>.</param>
/// <param name="ChangesSharing">
/// Whether the Save reaches the products sharing its sections' lines or linking its packaging, which then each get a version.
/// </param>
public sealed record ProductSaveRequest(
    Product Product,
    CostingParameters Costing,
    bool CostingChanged,
    RecipeDraft? Recipe,
    PackagingLinkDraft? PackagingLink,
    IReadOnlyList<(int PackagingMaterialId, int? UnitOfMeasureId, PackagingLineAuthoredField AuthoredField, decimal AuthoredValue)>? PackagingLines,
    BulkPackagingDraft? BulkPackaging,
    bool ChangesSharing)
{
    /// <summary>The tags the product carries now, when the form changed them; null when it didn't. Not in its versions.</summary>
    public IReadOnlyCollection<int>? TagIds { get; init; }
}
