using TinapayanBMS.ApplicationCore.Rms;

namespace TinapayanBMS.ApplicationCore.Planning;

/// <summary>
/// A product as the plan names, prices and reports it: its name and category, each of its sections' names and role, its
/// pieces per sellable unit, its price and cost (null when the copy has none), and the Wastage % it's priced with.
/// </summary>
public sealed record PlanProduct(
    int Id,
    string Name,
    IReadOnlyList<PlanSectionName> Sections,
    string? Category = null,
    bool IsComposite = false,
    int QuantityRequired = 1,
    RmsProductCosting? Costing = null,
    decimal WastagePercent = 0m,
    int? RecipeVersion = null,
    DateTime? RecipeVersionSavedAt = null)
{
    /// <summary>"Pandesal 40g v3", the recipe version a schedule and its Batch Sheets name; just the name before RMS has one.</summary>
    public string VersionText => RecipeVersion is { } version ? $"{Name} v{version}" : Name;
}

/// <summary>What a section is called: its linked sub-assembly's name, or else the product's name and its tab's.</summary>
public sealed record PlanSectionName(int SubAssemblyId, string SectionName, string? LinkedName, string RoleName);

/// <summary>
/// Everything a plan is worked out from, in ProductionPlanRules' terms: the products, their recipes, the ingredients and
/// the made ones' BOMs, and every raw material as the purchase requisition prices it, from the copy of TinapayanRMS (as
/// RMS's ProductionPlanSource was from its database). Made once per load, so an edit to the plan only does the plan's own
/// arithmetic.
/// </summary>
/// <param name="IngredientNames">Every ingredient's name, by id.</param>
/// <param name="MadeFrom">Each made ingredient's RMS sub-assembly, by the ingredient's id.</param>
/// <param name="Materials">Every raw material, packaging included, by id.</param>
public sealed record PlanningData(
    IReadOnlyDictionary<int, PlanProduct> Products,
    IReadOnlyDictionary<int, PlanRecipe> Recipes,
    IReadOnlyDictionary<int, PlanIngredient> Ingredients,
    ILookup<int, (int ComponentId, decimal Grams)> Boms,
    IReadOnlyDictionary<int, string> IngredientNames,
    IReadOnlyDictionary<int, int> MadeFrom,
    IReadOnlyDictionary<int, RmsMaterial> Materials)
{
    public static PlanningData Empty { get; } = From([], [], [], []);

    /// <summary>Each ingredient's allergens in RMS, by id; an ingredient with none isn't there.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> Allergens { get; init; } = new Dictionary<int, IReadOnlyList<string>>();

    /// <summary>Each ingredient's check-weigh tolerance in RMS, a percentage either way, by id; one with none isn't there.</summary>
    public IReadOnlyDictionary<int, decimal> Tolerances { get; init; } = new Dictionary<int, decimal>();

    /// <summary>The allergens of <paramref name="ingredientIds"/> together, each once, by name.</summary>
    public IReadOnlyList<string> AllergensOf(IEnumerable<int> ingredientIds) =>
        [.. ingredientIds.SelectMany(id => Allergens.GetValueOrDefault(id) ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>A raw material's name: the material's, else the ingredient's, else its id.</summary>
    public string NameOf(int id) =>
        Materials.GetValueOrDefault(id)?.Name ?? IngredientNames.GetValueOrDefault(id) ?? $"Raw material {id}";

    /// <summary>
    /// The plan's terms for the copy: a product with a recipe (every product RMS has in use); each ingredient by how it's
    /// sourced; each made ingredient's BOM in its order. A piece size or source RMS names in a way this app doesn't know
    /// yet is taken as none, so the section is noted as having no piece size and the ingredient as purchased, rather than the
    /// whole plan failing.
    /// </summary>
    public static PlanningData From(
        IReadOnlyList<RmsProduct> products,
        IReadOnlyList<RmsProductRecipe> recipes,
        IReadOnlyList<RmsIngredient> ingredients,
        IReadOnlyList<RmsBomLine> boms,
        IReadOnlyList<RmsMaterial>? materials = null)
    {
        var byId = products.ToDictionary(p => p.Id);
        var withRecipes = recipes.Where(r => byId.ContainsKey(r.ProductId)).ToList();
        return new PlanningData(
            withRecipes.ToDictionary(r => r.ProductId, r => ProductOf(byId[r.ProductId], r)),
            withRecipes.ToDictionary(r => r.ProductId, RecipeOf),
            ingredients.ToDictionary(i => i.Id, IngredientOf),
            boms.ToLookup(l => l.IngredientId, l => (l.ComponentIngredientId, l.Grams)),
            ingredients.ToDictionary(i => i.Id, i => i.Name),
            ingredients.Where(i => i.SubAssemblyId is not null).ToDictionary(i => i.Id, i => i.SubAssemblyId!.Value),
            (materials ?? []).ToDictionary(m => m.Id))
        {
            Allergens = ingredients.Where(i => i.Allergens is { Count: > 0 }).ToDictionary(i => i.Id, i => i.Allergens!),
            Tolerances = ingredients.Where(i => i.TolerancePercent is not null).ToDictionary(i => i.Id, i => i.TolerancePercent!.Value),
        };
    }

    private static PlanProduct ProductOf(RmsProduct product, RmsProductRecipe recipe) => new(
        product.Id,
        product.Name,
        [.. recipe.Sections.Select(s => new PlanSectionName(s.SubAssemblyId, s.SectionName, s.LinkedName, s.Role))],
        product.Category,
        product.IsComposite,
        recipe.QuantityRequired,
        recipe.Costing,
        recipe.WastagePercent,
        recipe.RecipeVersion,
        recipe.RecipeVersionSavedAt);

    /// <summary>What the plan needs of a product (RMS's ProductionPlanBuilder.RecipeOf): its sections, its packaging, and a composite's products.</summary>
    private static PlanRecipe RecipeOf(RmsProductRecipe recipe) => new(
        recipe.QuantityRequired,
        [
            .. recipe.Sections.Select(s =>
            {
                var (field, value) = Enum.TryParse<UsageAuthoredField>(s.AuthoredField, out var parsed) ? (parsed, s.AuthoredValue) : (UsageAuthoredField.WeightPerPiece, 0m);
                return new PlanSection(
                    s.SubAssemblyId,
                    [.. s.Lines.Select(l => (l.IngredientId, l.Grams))],
                    [.. s.AddIns.Select(a => (a.IngredientId, a.Grams))],
                    field,
                    value);
            }),
        ],
        [.. (recipe.PackagingPerUnit ?? []).Where(p => p.BaseQuantity > 0m).Select(p => (p.MaterialId, p.BaseQuantity))],
        [.. recipe.Components.Select(c => (c.ProductId, c.Quantity))],
        recipe.IncludesComponentPackaging);

    private static PlanIngredient IngredientOf(RmsIngredient i) => new(
        i.Id,
        Enum.TryParse<IngredientSource>(i.Source, out var source) ? source : IngredientSource.Purchased,
        i.WeightLossPercent ?? 0m,
        i.LinkedToId,
        i.WeightSharePercent);
}
