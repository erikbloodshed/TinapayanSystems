namespace TinapayanBMS.Domain.Entities;

/// <summary>An RMS ingredient (never packaging), as the last sync copied it, with what planning needs of it.</summary>
public sealed class RecipeIngredient
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int CategoryId { get; set; }

    public string CategoryName { get; set; } = string.Empty;

    /// <summary>Purchased, Made or Linked, as RMS names it.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Made only: the weight lost while making it.</summary>
    public decimal? WeightLossPercent { get; set; }

    /// <summary>Linked only: the ingredient it's cut from (egg white from the egg).</summary>
    public int? LinkedToId { get; set; }

    /// <summary>Linked only: how much of the weight of what it's cut from it is.</summary>
    public decimal? WeightSharePercent { get; set; }

    /// <summary>Made only: the RMS sub-assembly whose recipe it's made from.</summary>
    public int? SubAssemblyId { get; set; }

    /// <summary>The allergens it carries, by name, as "Milk, Egg"; null for none.</summary>
    public string? Allergens { get; set; }

    /// <summary>How far either way, as a percentage, a weighed amount may be off its grams and pass a check-weigh; null for none.</summary>
    public decimal? TolerancePercent { get; set; }
}
