using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A line on a stock card (SOP-PRD-001, section 5): one raw material's one lot at one location, in or out, in grams. A
/// card's balance is the sum of its lines; nothing changes a line once it's posted, so a correction is a line of its own
/// (an adjustment, once approved). The material is RMS's, by id, with its name kept as it was.
/// </summary>
public sealed class StockMovement
{
    public const int LotMaxLength = 50;
    public const int ReferenceMaxLength = 40;
    public const int TextMaxLength = 200;

    /// <summary>The expiry of a lot that has none: MMS doesn't track it for every material. In date on any day.</summary>
    public static readonly DateOnly NoExpiry = DateOnly.MaxValue;

    public long Id { get; set; }

    public DateTime At { get; set; }

    public int LocationId { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    public string Lot { get; set; } = string.Empty;

    public DateOnly Expiry { get; set; }

    public StockMovementKind Kind { get; set; }

    /// <summary>Grams in (above 0) or out (below 0).</summary>
    public decimal Quantity { get; set; }

    /// <summary>The form it was posted from: a requisition, a Batch Sheet or an adjustment's number.</summary>
    public string? Reference { get; set; }

    /// <summary>Why, for a loss or an adjustment.</summary>
    public string? Reason { get; set; }

    /// <summary>Who posted it: the location's custodian.</summary>
    public string By { get; set; } = string.Empty;

    /// <summary>Who confirmed it: QA, initialling a loss.</summary>
    public string? ConfirmedBy { get; set; }

    /// <summary>The Batch Sheet kit's line it was used by, for a use: each such line is posted once.</summary>
    public int? PackLineId { get; set; }
}
