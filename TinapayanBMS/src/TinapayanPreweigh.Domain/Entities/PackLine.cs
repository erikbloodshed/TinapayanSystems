namespace TinapayanPreweigh.Domain.Entities;

/// <summary>One ingredient weighed into a pack, as it was when weighed.</summary>
public sealed class PackLine
{
    public int Id { get; set; }

    public int PackId { get; set; }

    public int RmsIngredientId { get; set; }

    public string IngredientName { get; set; } = string.Empty;

    public decimal Grams { get; set; }

    public int SortOrder { get; set; }
}
