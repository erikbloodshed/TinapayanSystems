namespace TinapayanBMS.Domain.Entities;

/// <summary>One ingredient weighed into a pack, as it was when weighed.</summary>
public sealed class PackLine
{
    public int Id { get; set; }

    public int PackId { get; set; }

    public int RmsIngredientId { get; set; }

    public string IngredientName { get; set; } = string.Empty;

    public decimal Grams { get; set; }

    public int SortOrder { get; set; }

    /// <summary>What the Storekeeper actually weighed against <see cref="Grams"/>, the target (SOP-PRD-001, step 14); null until recorded.</summary>
    public decimal? ActualGrams { get; set; }

    /// <summary>The lot it was weighed from; a line from two lots names both.</summary>
    public string? Lot { get; set; }

    /// <summary>The lot's expiry.</summary>
    public DateOnly? Expiry { get; set; }
}
