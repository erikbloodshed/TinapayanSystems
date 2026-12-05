namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// One of a made ingredient's own extra ingredients on top of the sub-recipe it's made from (RawMaterial.SubRecipeId),
/// in grams, as a product's linked usage has UsageAddInLine. It belongs to the made ingredient, not to the
/// sub-recipe: two made ingredients made from the same base each keep their own, and neither changes the base itself.
/// The made ingredient's bill of materials is the sub-recipe's lines and these (IngredientBomLine).
/// </summary>
public sealed class IngredientAddInLine
{
    public int Id { get; set; }

    /// <summary>The made ingredient this add-in belongs to.</summary>
    public int IngredientId { get; set; }

    public RawMaterial? Ingredient { get; set; }

    /// <summary>The ingredient added, purchased, made or linked, but never one the sub-recipe already has.</summary>
    public int AddInIngredientId { get; set; }

    public RawMaterial? AddInIngredient { get; set; }

    /// <summary>The amount, always in grams: recipe lines have no unit of their own.</summary>
    public decimal Grams { get; set; }

    /// <summary>
    /// Where the line sits in the made ingredient's add-ins table, from 0: the user orders the lines by dragging them, and
    /// every save writes each one's position. Lines are read in this order, then by Id.
    /// </summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// The kit it's weighed out into (Settings → Kits); null for the batch's own kit, named after the sub-recipe it's made
    /// from (BatchRules). Only how a batch is laid out: no cost follows it.
    /// </summary>
    public int? KitId { get; set; }
}
