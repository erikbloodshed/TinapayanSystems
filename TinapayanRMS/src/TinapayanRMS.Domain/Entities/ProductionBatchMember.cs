namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// One of what shares a <see cref="ProductionBatch"/>: a product that uses its sub-recipe, or a made ingredient made from
/// it, exactly one of the two. By the product rather than its usage, as a product's Save writes its usages afresh; a product
/// uses a sub-recipe once. <see cref="SubRecipeId"/> is the batch's, kept here too (its foreign key is the batch's id and
/// sub-recipe together), so the database holds a use to one saved batch of its sub-recipe.
/// </summary>
public sealed class ProductionBatchMember
{
    public int Id { get; set; }

    public int ProductionBatchId { get; set; }

    public ProductionBatch? ProductionBatch { get; set; }

    /// <summary>The batch's sub-recipe.</summary>
    public int SubRecipeId { get; set; }

    /// <summary>The product sharing it; null for a made ingredient. Deleting the product for good takes it out.</summary>
    public int? ProductId { get; set; }

    /// <summary>The made ingredient sharing it; null for a product. Deleting the ingredient takes it out.</summary>
    public int? MadeIngredientId { get; set; }

    /// <summary>Its place among the batch's members, from 0.</summary>
    public int SortOrder { get; set; }
}
