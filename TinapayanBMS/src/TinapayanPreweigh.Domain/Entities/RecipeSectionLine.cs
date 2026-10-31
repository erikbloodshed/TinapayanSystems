namespace TinapayanPreweigh.Domain.Entities;

/// <summary>A line of a copied section, grams per batch: one of its sub-assembly's lines, or one of the product's add-ins.</summary>
public sealed class RecipeSectionLine
{
    public int Id { get; set; }

    public int SectionId { get; set; }

    /// <summary>One of the product's own add-ins on top of the sub-assembly, rather than one of its lines.</summary>
    public bool IsAddIn { get; set; }

    /// <summary>Where it sits among the section's lines, or among its add-ins, from 0.</summary>
    public int SortOrder { get; set; }

    public int IngredientId { get; set; }

    public string IngredientName { get; set; } = string.Empty;

    public decimal Grams { get; set; }
}
