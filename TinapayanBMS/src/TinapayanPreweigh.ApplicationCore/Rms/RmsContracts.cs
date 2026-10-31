namespace TinapayanPreweigh.ApplicationCore.Rms;

// TinapayanRMS's Recipe API records (/api/v1), copied from its Contracts/RecipeContracts.cs. They travel as JSON in
// camelCase, so a field RMS adds later is ignored here until it's copied too. Grams are always grams; an enum goes by its
// name, kept as a string.

public sealed record RmsStatus(string App, int ApiVersion);

public sealed record RmsError(string Error);

/// <param name="Source">Purchased, Made or Linked.</param>
public sealed record RmsIngredient(int Id, string Name, int CategoryId, string Category, string Source);

/// <param name="Type">Ingredient, or Made for a made ingredients' category.</param>
public sealed record RmsCategory(int Id, string Name, string Type);

/// <param name="Stage">Production or ResearchAndDevelopment.</param>
/// <param name="QuantityRequired">How many pieces make one sellable unit.</param>
public sealed record RmsProduct(int Id, string Name, string? Category, string Stage, bool IsComposite, int QuantityRequired);

/// <summary>A mix: an RMS sub-assembly with ingredients (a dough, a filling, …). OwnerProduct is set for a product's own one.</summary>
public sealed record RmsMix(int Id, string Name, int RoleId, string Role, int RoleSortOrder, decimal BatchWeight, string? OwnerProduct);

public sealed record RmsMixDetail(RmsMix Mix, IReadOnlyList<RmsMixLine> Lines);

/// <summary>Grams per batch.</summary>
public sealed record RmsMixLine(int IngredientId, string Ingredient, decimal Grams, bool IsFormulaBase);

public sealed record RmsSavedPlan(int Id, string Name, DateTime SavedAt, DateOnly? MakeOn, bool HalfBatches, IReadOnlyList<RmsPlanOrder> Lines);

/// <summary>A product to make and its sellable units; Product is its name, filled in by RMS.</summary>
public sealed record RmsPlanOrder(int ProductId, decimal Units, string? Product = null);

public sealed record RmsPlanRequest(IReadOnlyList<RmsPlanOrder> Orders, bool HalfBatches);

public sealed record RmsPlanResult(IReadOnlyList<RmsPlannedMix> Mixes, IReadOnlyList<RmsPrepared> Prepared, IReadOnlyList<string> Issues);

/// <param name="For">The products it's for and the pieces each takes ("Ube Roll 40 pcs").</param>
/// <param name="Batches">Whole batches, or half ones when the plan allows them.</param>
public sealed record RmsPlannedMix(int SubAssemblyId, string Name, string Role, string For, decimal Batches, decimal BatchWeight, IReadOnlyList<RmsPlanLine> LinesPerBatch);

/// <summary>A made ingredient the mixes take; its lines are grams in all, not per batch.</summary>
public sealed record RmsPrepared(int IngredientId, int? SubAssemblyId, string Name, decimal Grams, IReadOnlyList<RmsPlanLine> Lines);

public sealed record RmsPlanLine(int IngredientId, string Ingredient, decimal Grams);
