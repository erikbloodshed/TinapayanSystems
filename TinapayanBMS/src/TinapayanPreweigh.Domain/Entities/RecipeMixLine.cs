namespace TinapayanPreweigh.Domain.Entities;

/// <summary>One line of a copied mix: grams per batch.</summary>
public sealed class RecipeMixLine
{
    public int Id { get; set; }

    public int MixId { get; set; }

    /// <summary>Where it sits in the recipe, from 0.</summary>
    public int SortOrder { get; set; }

    public int IngredientId { get; set; }

    public string IngredientName { get; set; } = string.Empty;

    public decimal Grams { get; set; }

    /// <summary>Part of the 100% of the baker's percentage, usually the flour.</summary>
    public bool IsFormulaBase { get; set; }
}
