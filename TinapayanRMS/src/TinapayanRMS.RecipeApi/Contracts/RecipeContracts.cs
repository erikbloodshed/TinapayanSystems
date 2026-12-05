namespace TinapayanRMS.RecipeApi.Contracts;

// What the Recipe API sends and takes, as JSON in camelCase. Other apps keep their own copies of these, so a change here
// is a change to /api/v1: add to a record rather than rename or remove, or start /api/v2. Grams are always grams, as in
// every recipe line; an enum goes by its name. A sub-recipe's id is still SubAssemblyId here (and GoesIntoSubAssemblyId),
// the name it had when these were written: the app calls them sub-recipes since 2026-12-05, but the fields stay.

/// <summary>What /status answers: that this is the Recipe API, and which version of it.</summary>
public sealed record ApiStatus(string App, int ApiVersion);

/// <summary>A refusal: the request's problem, in a sentence to show the user.</summary>
public sealed record ApiError(string Error);

/// <summary>An ingredient (never packaging), with its category and how it's sourced (Purchased, Made or Linked).</summary>
/// <param name="WeightLossPercent">Made only: the weight lost while making it.</param>
/// <param name="LinkedToId">Linked only: the ingredient it's cut from (egg white from the egg).</param>
/// <param name="WeightSharePercent">Linked only: how much of the weight of what it's cut from it is.</param>
/// <param name="SubAssemblyId">Made only: the sub-recipe whose recipe it's made from.</param>
/// <param name="Allergens">The allergens it carries, by name (Milk, Egg, Wheat, …); empty for none. Added 2026-11-29.</param>
/// <param name="TolerancePercent">
/// How far either way, as a percentage, a weighed amount may be off its recipe's grams and pass a check-weigh; null when none
/// is set. Added 2026-11-29.
/// </param>
public sealed record IngredientInfo(
    int Id,
    string Name,
    int CategoryId,
    string Category,
    string Source,
    decimal? WeightLossPercent,
    int? LinkedToId,
    decimal? WeightSharePercent,
    int? SubAssemblyId,
    IReadOnlyList<string>? Allergens = null,
    decimal? TolerancePercent = null);

/// <summary>
/// One line of a made ingredient's bill of materials, for TinapayanBMS's planning. /boms gives each
/// made ingredient's lines in its BOM's order: the lines of the sub-recipe it's made from, then its own add-ins.
/// </summary>
/// <param name="KitId">
/// The kit it's weighed out into (/kits), the sub-recipe line's or the add-in's; null for the batch's own. Added
/// 2026-12-05.
/// </param>
public sealed record BomLineInfo(int IngredientId, int ComponentIngredientId, decimal Grams, bool IsAddIn, int? KitId = null);

/// <summary>An ingredient category (Type Ingredient) or a made ingredients' one (Type Made).</summary>
public sealed record CategoryInfo(int Id, string Name, string Type);

/// <summary>A product, not deleted. Stage is Production or Innovation (ResearchAndDevelopment until 2026-11-09).</summary>
/// <param name="QuantityRequired">How many pieces make one sellable unit.</param>
public sealed record ProductInfo(int Id, string Name, string? Category, string Stage, bool IsComposite, int QuantityRequired);

/// <summary>
/// A mix: a sub-recipe with ingredients (a dough, a filling, a topping, …), never a packaging set. One a product owns
/// (OwnerProduct set) is that product's own section.
/// </summary>
/// <param name="BatchWeight">What one batch weighs: its lines' grams.</param>
public sealed record MixInfo(int Id, string Name, int RoleId, string Role, int RoleSortOrder, decimal BatchWeight, string? OwnerProduct);

/// <summary>A mix and what goes into one batch of it, in the order the recipe lists them.</summary>
public sealed record MixDetail(MixInfo Mix, IReadOnlyList<MixLine> Lines);

/// <summary>One line of a mix: grams per batch.</summary>
/// <param name="IsFormulaBase">Part of the 100% of the baker's percentage, usually the flour.</param>
/// <param name="KitId">
/// The kit it's weighed out into ahead of mixing (/kits); null for the batch's own kit, named after the mix. Added
/// 2026-12-05.
/// </param>
public sealed record MixLine(int IngredientId, string Ingredient, decimal Grams, bool IsFormulaBase, int? KitId = null);

/// <summary>
/// One of the lots a batch's ingredients are weighed out into ahead of mixing (Settings → Kits): Main, Dry, Wet, … A line
/// names one by <see cref="Id"/>, or none for the batch's own kit, named after its sub-recipe, which comes after the
/// others. Added 2026-12-05.
/// </summary>
/// <param name="SortOrder">Its place: a batch lists its kits in this order.</param>
public sealed record KitInfo(int Id, string Name, int SortOrder);

/// <summary>
/// What a product is made of, as TinapayanBMS plans production from it: a
/// composite's products, or its sections in the recipe's order.
/// </summary>
/// <param name="QuantityRequired">How many pieces make one sellable unit.</param>
/// <param name="WastagePercent">
/// The Wastage % it's priced with, its category's or the shop-wide one: what TinapayanBMS's Production Results set
/// what fell short against.
/// </param>
/// <param name="PackagingPerUnit">Its packaging for one sellable unit, in each material's base unit (/materials).</param>
/// <param name="IncludesComponentPackaging">A composite that brings its products' packaging too.</param>
/// <param name="Costing">What it sells for and costs, as the Products screen prices it at buffered costs.</param>
/// <param name="RecipeVersion">
/// The number of its latest saved version (its History tab's), the recipe version its Production Schedule and Batch Sheets
/// name; null before its first. Added 2026-11-29.
/// </param>
/// <param name="RecipeVersionSavedAt">When that version was saved. Added 2026-11-29.</param>
public sealed record ProductRecipeInfo(
    int ProductId,
    int QuantityRequired,
    IReadOnlyList<ComponentInfo> Components,
    IReadOnlyList<SectionInfo> Sections,
    decimal WastagePercent,
    IReadOnlyList<PackagingPerUnitInfo> PackagingPerUnit,
    bool IncludesComponentPackaging,
    ProductCostingInfo Costing,
    int? RecipeVersion = null,
    DateTime? RecipeVersionSavedAt = null);

/// <summary>A packaging material a sellable unit takes, and how much of it in the material's base unit.</summary>
public sealed record PackagingPerUnitInfo(int MaterialId, decimal BaseQuantity);

/// <summary>
/// A product's price and cost for one sellable unit, for TinapayanBMS's plan sales and profit.
/// </summary>
/// <param name="CurrentPrice">The price it sells at, with VAT; null when none is set, and its worked-out price stands in.</param>
/// <param name="SellingPrice">The price its costing works out, with VAT.</param>
/// <param name="BaseCost">Its ingredients, packaging, wastage, labor, overhead and administrative, VAT out.</param>
public sealed record ProductCostingInfo(decimal? CurrentPrice, decimal SellingPrice, decimal VatPercent, decimal BaseCost);

/// <summary>
/// A raw material, ingredient or packaging, as TinapayanBMS's purchase requisition needs it: its base
/// unit and buffered cost, and what it's bought in at its cost brand's price.
/// </summary>
/// <param name="Type">Ingredient or Packaging.</param>
/// <param name="Unit">Its base unit's abbreviation: "g" for an ingredient, "pc" or "m" for packaging.</param>
/// <param name="CostPerBaseUnit">Its buffered cost per base unit; 0 with none yet.</param>
/// <param name="BuyUnit">What it's bought in, "sack"; null with no price.</param>
/// <param name="BaseUnitsPerBuyUnit">Base units in one: 25,000 for a 25 kg sack.</param>
/// <param name="BuyUnitPrice">What one costs at the brand price its cost comes from; null with no price.</param>
public sealed record MaterialInfo(
    int Id,
    string Name,
    string Type,
    string Unit,
    decimal CostPerBaseUnit,
    string? BuyUnit,
    decimal BaseUnitsPerBuyUnit,
    decimal? BuyUnitPrice);

/// <summary>A product in a composite, and how many of its sellable units go in one of the composite.</summary>
public sealed record ComponentInfo(int ProductId, int Quantity);

/// <summary>
/// One section of a product's recipe: the sub-recipe it's made from, how big a piece is, its lines and the product's own
/// add-ins on top, in grams per batch, and its lines that are the product's other sections.
/// </summary>
/// <param name="SectionName">Its tab's name: its role, with its label when the role comes more than once ("Filling: Ube").</param>
/// <param name="LinkedName">The linked sub-recipe's name; null for the product's own section.</param>
/// <param name="AuthoredField">WeightPerPiece or Yield: which of the two <paramref name="AuthoredValue"/> is.</param>
/// <param name="GoesIntoSubAssemblyId">
/// No longer set, always null: from 2026-11-23 to 11-24 a section could go whole into another, which
/// <paramref name="SectionLines"/> replaced. Kept, as a field once served is never taken away.
/// </param>
/// <param name="SectionLines">
/// Its lines that are the product's other sections, as a sponge on the dough's lines, in grams per batch of this one; empty
/// for most. Make that much of each for each batch of this one: the rest of its batch is its own pieces, if it has a piece
/// size, which share out only what's left.
/// </param>
/// <param name="IsLocked">
/// The product's other sections use it and it's locked as their ingredient: it has no pieces of its own, so
/// <paramref name="AuthoredValue"/> is 0; make only what they take of it.
/// </param>
public sealed record SectionInfo(
    int SubAssemblyId,
    string SectionName,
    string? LinkedName,
    string Role,
    string AuthoredField,
    decimal AuthoredValue,
    IReadOnlyList<PlanLine> Lines,
    IReadOnlyList<PlanLine> AddIns,
    int? GoesIntoSubAssemblyId = null,
    IReadOnlyList<SectionLineInfo>? SectionLines = null,
    bool IsLocked = false);

/// <summary>A line of a section that is another of the product's sections, by its <see cref="SectionInfo.SubAssemblyId"/>, and its grams.</summary>
/// <param name="KitId">The kit it's weighed out into (/kits); null for the batch's own. Added 2026-12-05.</param>
public sealed record SectionLineInfo(int SubAssemblyId, string SectionName, decimal Grams, int? KitId = null);

/// <summary>An ingredient and its grams: a line of a section of a product's recipe, or one of its add-ins.</summary>
/// <param name="KitId">The kit it's weighed out into (/kits); null for the batch's own. Added 2026-12-05.</param>
public sealed record PlanLine(int IngredientId, string Ingredient, decimal Grams, int? KitId = null);
