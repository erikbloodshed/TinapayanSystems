namespace TinapayanPreweigh.Domain.Entities;

/// <summary>
/// An RMS ingredient category, as the last sync from TinapayanRMS copied it (RmsSync). The copy's rows are keyed by
/// RMS's own ids, and every sync replaces them all.
/// </summary>
public sealed class RecipeCategory
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Ingredient, or Made for a made ingredients' category.</summary>
    public string Type { get; set; } = string.Empty;
}
