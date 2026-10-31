namespace TinapayanPreweigh.Domain.Entities;

/// <summary>
/// One section of a copied product's recipe: the RMS sub-assembly it's made from, how big a piece is, and its lines and the
/// product's own add-ins (RecipeSectionLine), in grams per batch.
/// </summary>
public sealed class RecipeSection
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    /// <summary>Where it sits in the recipe, from 0.</summary>
    public int SortOrder { get; set; }

    public int SubAssemblyId { get; set; }

    /// <summary>Its tab's name in RMS: its role, with its label when the role comes more than once ("Filling: Ube").</summary>
    public string SectionName { get; set; } = string.Empty;

    /// <summary>The linked sub-assembly's name; null for the product's own section.</summary>
    public string? LinkedName { get; set; }

    public string RoleName { get; set; } = string.Empty;

    /// <summary>WeightPerPiece or Yield, as RMS names it: which of the two <see cref="AuthoredValue"/> is.</summary>
    public string AuthoredField { get; set; } = string.Empty;

    public decimal AuthoredValue { get; set; }

    public List<RecipeSectionLine> Lines { get; set; } = [];
}
