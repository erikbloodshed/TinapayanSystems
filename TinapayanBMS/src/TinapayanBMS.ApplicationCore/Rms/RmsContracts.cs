namespace TinapayanBMS.ApplicationCore.Rms;

// TinapayanRMS's Recipe API records (/api/v1), copied from its Contracts/RecipeContracts.cs. They travel as JSON in
// camelCase, so a field RMS adds later is ignored here until it's copied too. Grams are always grams; an enum goes by its
// name, kept as a string.

public sealed record RmsStatus(string App, int ApiVersion);

public sealed record RmsError(string Error);

/// <param name="Source">Purchased, Made or Linked.</param>
/// <param name="WeightLossPercent">Made only: the weight lost while making it.</param>
/// <param name="LinkedToId">Linked only: the ingredient it's cut from (egg white from the egg).</param>
/// <param name="WeightSharePercent">Linked only: how much of the weight of what it's cut from it is.</param>
/// <param name="SubAssemblyId">Made only: the sub-assembly whose recipe it's made from.</param>
/// <param name="Allergens">The allergens it carries, by name; null from an RMS before 2026-11-29 or a test, as none.</param>
/// <param name="TolerancePercent">How far either way a weighed amount may be off its grams and pass a check-weigh; null for none.</param>
public sealed record RmsIngredient(
    int Id,
    string Name,
    int CategoryId,
    string Category,
    string Source,
    decimal? WeightLossPercent = null,
    int? LinkedToId = null,
    decimal? WeightSharePercent = null,
    int? SubAssemblyId = null,
    IReadOnlyList<string>? Allergens = null,
    decimal? TolerancePercent = null);

/// <summary>One line of a made ingredient's BOM; /boms gives each one's lines in order, its sub-assembly's then its add-ins.</summary>
public sealed record RmsBomLine(int IngredientId, int ComponentIngredientId, decimal Grams, bool IsAddIn);

/// <param name="Type">Ingredient, or Made for a made ingredients' category.</param>
public sealed record RmsCategory(int Id, string Name, string Type);

/// <param name="Stage">Production or ResearchAndDevelopment.</param>
/// <param name="QuantityRequired">How many pieces make one sellable unit.</param>
public sealed record RmsProduct(int Id, string Name, string? Category, string Stage, bool IsComposite, int QuantityRequired);

/// <summary>What a product is made of, as RMS's Production Plan read it: a composite's products, or its sections in order.</summary>
/// <param name="WastagePercent">The Wastage % it's priced with: what Production Results set what fell short against.</param>
/// <param name="PackagingPerUnit">Its packaging for one sellable unit, in each material's base unit; null from a test as none.</param>
/// <param name="IncludesComponentPackaging">A composite that brings its products' packaging too.</param>
/// <param name="Costing">What it sells for and costs; null from a test as nothing.</param>
/// <param name="RecipeVersion">Its latest version's number in RMS, the recipe version; null before its first, or from an older RMS.</param>
/// <param name="RecipeVersionSavedAt">When that version was saved.</param>
public sealed record RmsProductRecipe(
    int ProductId,
    int QuantityRequired,
    IReadOnlyList<RmsComponent> Components,
    IReadOnlyList<RmsSection> Sections,
    decimal WastagePercent = 0m,
    IReadOnlyList<RmsPackagingPerUnit>? PackagingPerUnit = null,
    bool IncludesComponentPackaging = false,
    RmsProductCosting? Costing = null,
    int? RecipeVersion = null,
    DateTime? RecipeVersionSavedAt = null);

/// <summary>A packaging material a sellable unit takes, and how much of it in the material's base unit.</summary>
public sealed record RmsPackagingPerUnit(int MaterialId, decimal BaseQuantity);

/// <summary>A product's price and cost for one sellable unit, as RMS's Products screen prices it at buffered costs.</summary>
/// <param name="CurrentPrice">The price it sells at, with VAT; null when none is set, and its worked-out price stands in.</param>
/// <param name="SellingPrice">The price its costing works out, with VAT.</param>
/// <param name="BaseCost">Its ingredients, packaging, wastage, labor, overhead and administrative, VAT out.</param>
public sealed record RmsProductCosting(decimal? CurrentPrice, decimal SellingPrice, decimal VatPercent, decimal BaseCost);

/// <summary>A raw material, ingredient or packaging, as a purchase requisition needs it.</summary>
/// <param name="Type">Ingredient or Packaging.</param>
/// <param name="Unit">Its base unit's abbreviation: "g" for an ingredient, "pc" or "m" for packaging.</param>
/// <param name="CostPerBaseUnit">Its buffered cost per base unit; 0 with none yet.</param>
/// <param name="BuyUnit">What it's purchased in, "sack"; null with no price.</param>
/// <param name="BaseUnitsPerBuyUnit">Base units in one: 25,000 for a 25 kg sack.</param>
/// <param name="BuyUnitPrice">What one costs at the brand price its cost comes from; null with no price.</param>
public sealed record RmsMaterial(
    int Id,
    string Name,
    string Type,
    string Unit,
    decimal CostPerBaseUnit,
    string? BuyUnit,
    decimal BaseUnitsPerBuyUnit,
    decimal? BuyUnitPrice);

/// <summary>A product in a composite, and how many of its sellable units go in one of the composite.</summary>
public sealed record RmsComponent(int ProductId, int Quantity);

/// <summary>One section of a product's recipe, its lines and the product's own add-ins in grams per batch.</summary>
/// <param name="SectionName">Its tab's name: its role, with its label when the role comes more than once ("Filling: Ube").</param>
/// <param name="LinkedName">The linked sub-assembly's name; null for the product's own section.</param>
/// <param name="AuthoredField">WeightPerPiece or Yield: which of the two <paramref name="AuthoredValue"/> is.</param>
public sealed record RmsSection(
    int SubAssemblyId,
    string SectionName,
    string? LinkedName,
    string Role,
    string AuthoredField,
    decimal AuthoredValue,
    IReadOnlyList<RmsPlanLine> Lines,
    IReadOnlyList<RmsPlanLine> AddIns);

/// <summary>A mix: an RMS sub-assembly with ingredients (a dough, a filling, …). OwnerProduct is set for a product's own one.</summary>
public sealed record RmsMix(int Id, string Name, int RoleId, string Role, int RoleSortOrder, decimal BatchWeight, string? OwnerProduct);

public sealed record RmsMixDetail(RmsMix Mix, IReadOnlyList<RmsMixLine> Lines);

/// <summary>Grams per batch.</summary>
public sealed record RmsMixLine(int IngredientId, string Ingredient, decimal Grams, bool IsFormulaBase);

public sealed record RmsPlanLine(int IngredientId, string Ingredient, decimal Grams);
