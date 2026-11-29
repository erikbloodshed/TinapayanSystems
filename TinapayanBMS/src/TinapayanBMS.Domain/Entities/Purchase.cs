namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A purchase (SOP-PRD-001, step 7, control C6): raised by the P&amp;W Officer for a Material Requirement's shortfall, with
/// its estimated cost and the date it must arrive by; approved by Upper Management before it's ordered; then placed by the
/// P&amp;W Officer, whose confirmed price, when it comes in above what was approved, sends it back to Upper Management rather
/// than committing the money. Received against on Receiving (step 8). Numbered PO-YYYY-####.
/// </summary>
public sealed class Purchase
{
    public const int NumberMaxLength = 20;
    public const int TextMaxLength = 200;

    public int Id { get; set; }

    /// <summary>PO-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public DateTime RaisedAt { get; set; }

    public string RaisedBy { get; set; } = string.Empty;

    public string Supplier { get; set; } = string.Empty;

    /// <summary>The date it must arrive by: for the fresh ingredients of high-risk products, as close to production as the supplier allows.</summary>
    public DateOnly NeededBy { get; set; }

    /// <summary>The requirement whose shortfall it buys.</summary>
    public int? MaterialRequirementId { get; set; }

    /// <summary>What it's expected to cost: its lines' estimate, or the confirmed price that sent it back for approval again.</summary>
    public decimal EstimatedCost { get; set; }

    /// <summary>Upper Management's decision: true approved, false declined, null not yet.</summary>
    public bool? Approved { get; set; }

    public string? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? DeclineReason { get; set; }

    /// <summary>The price the supplier confirmed as it was placed, at most what was approved.</summary>
    public decimal? ConfirmedCost { get; set; }

    public string? OrderedBy { get; set; }

    public DateTime? OrderedAt { get; set; }

    public uint Version { get; set; }

    public List<PurchaseLine> Lines { get; set; } = [];
}

/// <summary>One material of a purchase: whole buy units, their grams, and their estimated cost.</summary>
public sealed class PurchaseLine
{
    public int Id { get; set; }

    public int PurchaseId { get; set; }

    public int SortOrder { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    /// <summary>The grams ordered: whole buy units' worth.</summary>
    public decimal Grams { get; set; }

    /// <summary>"3 bags": what's ordered, as it's bought.</summary>
    public string BuyText { get; set; } = string.Empty;

    /// <summary>Its estimate from the recipe copy's buy price; null with no price in RMS.</summary>
    public decimal? EstimatedCost { get; set; }
}
