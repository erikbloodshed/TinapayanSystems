namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// An RMS product and its recipe as RMS's Production Plan reads it, as the last sync copied it: a composite's products,
/// or its sections, its packaging, and its price and cost. What the Plan screen plans and prices from.
/// </summary>
public sealed class RecipeProduct
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Category { get; set; }

    /// <summary>Production or ResearchAndDevelopment.</summary>
    public string Stage { get; set; } = string.Empty;

    public bool IsComposite { get; set; }

    /// <summary>How many pieces make one sellable unit.</summary>
    public int QuantityRequired { get; set; } = 1;

    /// <summary>The Wastage % it's priced with in RMS: what Production Results set what fell short against.</summary>
    public decimal WastagePercent { get; set; }

    /// <summary>A composite that brings its products' packaging into the purchase requisition too.</summary>
    public bool IncludesComponentPackaging { get; set; }

    /// <summary>The price it sells at, with VAT; null when RMS has none set, and <see cref="SellingPrice"/> stands in.</summary>
    public decimal? CurrentPrice { get; set; }

    /// <summary>The price RMS's costing works out for it, with VAT.</summary>
    public decimal SellingPrice { get; set; }

    public decimal VatPercent { get; set; }

    /// <summary>What one sellable unit costs, VAT out: its ingredients, packaging, wastage, labor, overhead and administrative.</summary>
    public decimal BaseCost { get; set; }

    /// <summary>The copy has its price and cost: a product synced before it had them has none.</summary>
    public bool HasCosting { get; set; }

    /// <summary>Its latest version's number in RMS: the recipe version its schedules and Batch Sheets name. Null before its first.</summary>
    public int? RecipeVersion { get; set; }

    /// <summary>When that version was saved in RMS.</summary>
    public DateTime? RecipeVersionSavedAt { get; set; }

    public List<RecipeProductComponent> Components { get; set; } = [];

    public List<RecipeSection> Sections { get; set; } = [];

    public List<RecipeProductPackaging> Packaging { get; set; } = [];
}
