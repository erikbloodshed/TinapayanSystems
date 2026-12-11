namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A Stock Adjustment Request (SOP-PRD-001, section 7): one difference between a count and a stock card, for one lot at one
/// location. The custodian raises it; the Production Planner investigates with them and writes down the cause; Upper
/// Management approves it or not; and only then does the custodian post it, the difference going onto the card as an
/// adjustment. Nobody corrects a card by writing in the counted figure. Numbered SAR-YYYY-####.
/// </summary>
public sealed class StockAdjustment
{
    public const int NumberMaxLength = 20;

    public int Id { get; set; }

    /// <summary>SAR-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public DateTime RaisedAt { get; set; }

    public string RaisedBy { get; set; } = string.Empty;

    public int LocationId { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    public string Lot { get; set; } = string.Empty;

    public DateOnly Expiry { get; set; }

    /// <summary>The card's balance of the lot as it was raised.</summary>
    public decimal CardGrams { get; set; }

    public decimal CountedGrams { get; set; }

    /// <summary>The cause found, written by the Production Planner who investigated.</summary>
    public string? Cause { get; set; }

    public string? InvestigatedBy { get; set; }

    public DateTime? InvestigatedAt { get; set; }

    /// <summary>Upper Management's decision: true approved, false declined, null not yet.</summary>
    public bool? Approved { get; set; }

    public string? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? PostedBy { get; set; }

    public DateTime? PostedAt { get; set; }

    public uint Version { get; set; }
}
