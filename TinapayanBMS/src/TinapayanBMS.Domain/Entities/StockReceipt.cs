namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A receiving record (SOP-PRD-001, step 8, control C7): a delivery checked against what was ordered for item, quantity,
/// grade, expiry and condition, and temperature for chilled goods. Bulk goes to a primary storage location, received by the
/// P&amp;W Officer; what's delivered straight to pre-weigh is received by a Storekeeper. What passes goes onto the
/// location's stock cards; what fails is rejected, with its reason, and goes onto none. Numbered RR-YYYY-####, and kept as
/// it was posted.
/// </summary>
public sealed class StockReceipt
{
    public const int NumberMaxLength = 20;
    public const int TextMaxLength = 100;

    public int Id { get; set; }

    /// <summary>RR-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public DateTime ReceivedAt { get; set; }

    public int LocationId { get; set; }

    public string Supplier { get; set; } = string.Empty;

    /// <summary>The supplier's delivery receipt or invoice number.</summary>
    public string? DeliveryReference { get; set; }

    public string ReceivedBy { get; set; } = string.Empty;

    public string? Notes { get; set; }

    /// <summary>The purchase it was received against, if any (step 8: checked against the purchase order).</summary>
    public int? PurchaseId { get; set; }

    public List<StockReceiptLine> Lines { get; set; } = [];
}

/// <summary>One material of a delivery: what came, its lot and expiry, and whether it passed the receiving check.</summary>
public sealed class StockReceiptLine
{
    public int Id { get; set; }

    public int StockReceiptId { get; set; }

    public int SortOrder { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    /// <summary>Grams.</summary>
    public decimal Quantity { get; set; }

    public string Lot { get; set; } = string.Empty;

    public DateOnly Expiry { get; set; }

    /// <summary>For chilled goods, its temperature on arrival (°C).</summary>
    public decimal? TemperatureC { get; set; }

    public bool IsAccepted { get; set; } = true;

    public string? RejectReason { get; set; }
}
