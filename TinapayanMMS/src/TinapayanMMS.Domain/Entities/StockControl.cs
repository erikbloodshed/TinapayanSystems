using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A wastage report (WR) or a stock adjustment (ADJ) (docs/adr/0024): a draft until submitted, which numbers it; approved
/// by someone with Stock Control's Approve right who didn't raise it, which posts it, or declined with why. A posted one
/// never changes.
/// </summary>
public sealed class StockAdjustment
{
    public const int RemarksMaxLength = 500;
    public const int ReasonMaxLength = 300;

    public int Id { get; set; }

    public AdjustmentKind Kind { get; set; }

    /// <summary>WR-YYYY-#### or ADJ-YYYY-####, given as it's first submitted.</summary>
    public string? Number { get; set; }

    public AdjustmentStatus Status { get; set; }

    public DateOnly AdjustedOn { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Why it was declined.</summary>
    public string? Reason { get; set; }

    public int CreatedByUserId { get; set; }

    public int? PostedByUserId { get; set; }

    public DateTime? PostedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<StockAdjustmentLine> Lines { get; set; } = [];
}

/// <summary>
/// An adjustment's line: an item at a place (docs/adr/0049), what was there when it was typed (Before) and the change, in
/// standard units: below 0 for wastage, either way for an adjustment.
/// </summary>
public sealed class StockAdjustmentLine
{
    public int Id { get; set; }

    public int StockAdjustmentId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    public decimal Before { get; set; }

    public decimal Change { get; set; }

    /// <summary>Why it was wasted; on a wastage report's line only.</summary>
    public WastageReason? WastageReason { get; set; }
}

/// <summary>
/// A count sheet (CS): its lines added one by one or by location, each with a snapshot of what's on hand as it's added
/// (docs/adr/0064); the counts are typed while issuing goes on; Complete posts each line's count less its snapshot and locks it,
/// until Reopen; the next Complete posts only what changed (docs/adr/0065). Cancelled any time it's open.
/// </summary>
public sealed class CountSheet
{
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>CS-YYYY-####, given as it's made.</summary>
    public string Number { get; set; } = string.Empty;

    public CountSheetStatus Status { get; set; }

    public DateOnly CountedOn { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    /// <summary>When it was first saved.</summary>
    public DateTime? StartedAt { get; set; }

    public int? CompletedByUserId { get; set; }

    /// <summary>When Complete last posted to stock; it stays as the sheet is reopened.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>The day the count was finished, as typed (docs/adr/0064); null on a sheet completed before there was one.</summary>
    public DateOnly? CompletedOn { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<CountSheetLine> Lines { get; set; } = [];
}

/// <summary>A count sheet's line: an item at a place, what was on hand as it was added, and what was counted.</summary>
public sealed class CountSheetLine
{
    public int Id { get; set; }

    public int CountSheetId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    /// <summary>On hand as the line was added, below 0 where the business allows that; null on a sheet from before docs/adr/0064 whose count never started.</summary>
    public decimal? Snapshot { get; set; }

    /// <summary>What was counted, in standard units; null until it's typed. Worked out from the packs and the loose where it has a unit.</summary>
    public decimal? Counted { get; set; }

    /// <summary>The item's counting unit as the line was added (docs/adr/0060); null for the standard unit.</summary>
    public int? UnitId { get; set; }

    /// <summary>Standard units in one of <see cref="UnitId"/> as the line was added: a later change of the item doesn't change it.</summary>
    public decimal? UomFactor { get; set; }

    /// <summary>How many of <see cref="UnitId"/> were counted: 3 sacks.</summary>
    public decimal? Packs { get; set; }

    /// <summary>What was in opened packs, in standard units: 7.5 kg.</summary>
    public decimal? Loose { get; set; }
}

/// <summary>A stock transfer (ST): items moved from one place to another; a draft until posted, then never changed.</summary>
public sealed class StockTransfer
{
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>ST-YYYY-####, given as it's posted; null for a draft.</summary>
    public string? Number { get; set; }

    public ReceiptStatus Status { get; set; }

    public DateOnly TransferredOn { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    public int? PostedByUserId { get; set; }

    public DateTime? PostedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<StockTransferLine> Lines { get; set; } = [];
}

/// <summary>A transfer's line: how much of an item, in standard units, from one place to another.</summary>
public sealed class StockTransferLine
{
    public int Id { get; set; }

    public int StockTransferId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int FromLocationId { get; set; }

    public string FromSublocation { get; set; } = string.Empty;

    public int ToLocationId { get; set; }

    public string ToSublocation { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}
