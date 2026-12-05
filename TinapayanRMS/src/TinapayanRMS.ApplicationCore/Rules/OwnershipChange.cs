namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// What a product's Save was refused over when a role's Product-owned was changed in Settings since the form took the
/// product: the sub-recipe whose owner changed, and whether it's the product's own now or on the Sub-Recipes screen
/// (SavedVersionRules.OwnershipChanged).
/// </summary>
public sealed record OwnershipChange(int SubRecipeId, string Name, bool IsOwnNow);
