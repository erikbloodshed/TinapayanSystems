namespace TinapayanBMS.Domain.Enums;

/// <summary>What a line on a stock card records (SOP-PRD-001, section 5: the stock cards' columns).</summary>
public enum StockMovementKind
{
    /// <summary>A delivery received and inspected (step 8).</summary>
    Receipt,

    /// <summary>Released from this location against a requisition, or excess sent back (step 12).</summary>
    TransferOut,

    /// <summary>Counted in from another location (step 13).</summary>
    TransferIn,

    /// <summary>Weighed into a batch's kit (step 14).</summary>
    Used,

    /// <summary>A spill, a damaged container or material thrown away, with its reason, initialled by QA (section 7).</summary>
    Loss,

    /// <summary>A count's difference, posted once Upper Management approved its Stock Adjustment Request (section 7).</summary>
    Adjustment,
}
