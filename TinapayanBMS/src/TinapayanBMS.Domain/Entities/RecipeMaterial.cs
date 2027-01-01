namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// An RMS raw material, ingredient or packaging, as the last sync copied it for the purchase requisition: its base unit,
/// its buffered cost, and what it's purchased in at the price of the brand its cost comes from.
/// </summary>
public sealed class RecipeMaterial
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Ingredient or Packaging, as RMS names it.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Its base unit's abbreviation: "g" for an ingredient, "pc" or "m" for packaging.</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>Its buffered cost per base unit; 0 with none yet.</summary>
    public decimal CostPerBaseUnit { get; set; }

    /// <summary>What it's purchased in, "sack"; null with no price.</summary>
    public string? BuyUnit { get; set; }

    /// <summary>Base units in one: 25,000 for a 25 kg sack.</summary>
    public decimal BaseUnitsPerBuyUnit { get; set; } = 1m;

    /// <summary>What one costs; null with no price.</summary>
    public decimal? BuyUnitPrice { get; set; }
}
