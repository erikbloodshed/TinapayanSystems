namespace TinapayanPreweigh.Domain.Entities;

/// <summary>A packaging material one sellable unit of a copied product takes, in the material's base unit.</summary>
public sealed class RecipeProductPackaging
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    /// <summary>Where it sits among the product's packaging, from 0.</summary>
    public int SortOrder { get; set; }

    /// <summary>The RMS raw material (RecipeMaterial).</summary>
    public int MaterialId { get; set; }

    public decimal BaseQuantity { get; set; }
}
