namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// What Production asks of an order for one of TinapayanRMS's products (SOP-PRD-001, steps 2 and 3): the minimum notice
/// the Production Planner publishes, how much the business can make in a day, and, for a product on QA's High-Risk Product
/// List, QA's limits and the storage and consume-by instruction the customer is given. A product with no rule is checked
/// only for being on the current product list.
/// </summary>
public sealed class ProductRule
{
    public const int TextMaxLength = 300;

    /// <summary>The product's id in TinapayanRMS (and in the recipe copy).</summary>
    public int RmsProductId { get; set; }

    /// <summary>Its name at the last save, for a product RMS no longer has.</summary>
    public string CachedName { get; set; } = string.Empty;

    /// <summary>The fewest hours between an order reaching Production and its pickup or delivery; null for none.</summary>
    public int? MinimumNoticeHours { get; set; }

    /// <summary>The most units of it the business makes in a day, all orders together; null for no limit.</summary>
    public decimal? DailyCapacity { get; set; }

    /// <summary>On QA's High-Risk Product List: cream puffs, chicken pies, other savory products.</summary>
    public bool IsHighRisk { get; set; }

    /// <summary>QA's limit on the hours from production to the customer.</summary>
    public int? MaxHoursToCustomer { get; set; }

    /// <summary>QA's limit on the units made in a day.</summary>
    public decimal? MaxPerDay { get; set; }

    /// <summary>The chiller space it takes, as QA words it ("1 tray per 12").</summary>
    public string? ChillerSpace { get; set; }

    /// <summary>The temperature it's held at, as QA words it ("0–5 °C").</summary>
    public string? HoldingTemperature { get; set; }

    /// <summary>How it must be moved ("chilled van").</summary>
    public string? TransportNeeds { get; set; }

    /// <summary>The storage and consume-by instruction for the customer, written on the acceptance.</summary>
    public string? StorageInstructions { get; set; }

    /// <summary>PostgreSQL's xmin (SavedVersionRules).</summary>
    public uint Version { get; set; }
}
