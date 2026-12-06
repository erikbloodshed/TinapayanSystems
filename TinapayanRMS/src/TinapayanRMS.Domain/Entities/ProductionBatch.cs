namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// A batch the shop mixes, saved under a name on Batches' Saved tab ("Morning Sweet Dough"): one sub-recipe, mixed once at
/// <see cref="Multiplier"/> times its recipe, then divided among the products (and made ingredients) picked to share it,
/// each putting its own add-ins and section lines into its share. A use of a sub-recipe is in at most one saved batch, so
/// the products ordered say which batches to make. Unlike Batches' Worked Out list, which BatchRules.Group works out on
/// every read, it's kept until deleted; it prices nothing.
/// </summary>
public sealed class ProductionBatch
{
    public int Id { get; set; }

    /// <summary>Unique, ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The recipe it mixes: never a packaging set, and fixed once saved, as each member names it too. Deleting the
    /// sub-recipe is refused while a batch is of it (Sub-Recipes' Delete), but a product's own taken out of its recipe takes
    /// its batches with it.
    /// </summary>
    public int SubRecipeId { get; set; }

    public SubRecipe? SubRecipe { get; set; }

    /// <summary>How many of the sub-recipe's batches one of it is: 2.5 mixes the recipe's lines times 2.5. Above 0.</summary>
    public decimal Multiplier { get; set; } = 1m;

    /// <summary>When it was last saved, in the shop's local time: what its Save is checked against.</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>What shares it, in the order they were picked.</summary>
    public List<ProductionBatchMember> Members { get; set; } = [];
}
