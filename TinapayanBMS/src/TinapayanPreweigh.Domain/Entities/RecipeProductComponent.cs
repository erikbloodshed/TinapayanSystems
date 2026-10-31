namespace TinapayanPreweigh.Domain.Entities;

/// <summary>A product in a copied composite, and how many of its sellable units go in one of the composite.</summary>
public sealed class RecipeProductComponent
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    /// <summary>Where it sits in the composite, from 0.</summary>
    public int SortOrder { get; set; }

    public int ComponentProductId { get; set; }

    public int Quantity { get; set; }
}
