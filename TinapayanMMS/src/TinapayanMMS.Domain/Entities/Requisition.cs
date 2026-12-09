using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A material requisition, MRS (the Requisitions screen, docs/adr/0024): production asks the warehouse for materials for one
/// of TinapayanBMS's job orders, named by its reference as typed. A draft until submitted, which numbers it; approved, each
/// line's quantity at most what was asked, or rejected with why, by someone with the Approve right who didn't raise it;
/// then released (Phase 9), in part or in full, or closed short; or cancelled before anything is released.
/// </summary>
public sealed class Requisition
{
    public const int JobOrderMaxLength = 50;
    public const int ReasonMaxLength = 300;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>MRS-YYYY-####, given as it's first submitted; null for a draft never submitted.</summary>
    public string? Number { get; set; }

    public RequisitionStatus Status { get; set; }

    public DateOnly RequestedOn { get; set; }

    /// <summary>The day production needs it: a release takes only lots still in date then (docs/adr/0023).</summary>
    public DateOnly NeededOn { get; set; }

    /// <summary>TinapayanBMS's job order reference, as typed: PS-2026-0012.</summary>
    public string JobOrder { get; set; } = string.Empty;

    /// <summary>Where it's released from, as a rule: a release looks there first.</summary>
    public int IssueFromLocationId { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    public int? ApprovedByUserId { get; set; }

    public DateTime? ApprovedAt { get; set; }

    /// <summary>Why it was rejected, closed short or cancelled.</summary>
    public string? Reason { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<RequisitionLine> Lines { get; set; } = [];
}

/// <summary>A requisition's line: an item in one of its units, what was asked, what was approved, and what's been released.</summary>
public sealed class RequisitionLine
{
    public int Id { get; set; }

    public int RequisitionId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int UnitId { get; set; }

    public decimal UomFactor { get; set; }

    /// <summary>What was asked, in the line's unit.</summary>
    public decimal Quantity { get; set; }

    public decimal StandardQuantity { get; set; }

    /// <summary>What was approved, in the line's unit: at most what was asked. Null until it's approved.</summary>
    public decimal? ApprovedQuantity { get; set; }

    public decimal? ApprovedStandardQuantity { get; set; }

    /// <summary>What the releases have taken against it, in standard units.</summary>
    public decimal ReleasedStandardQuantity { get; set; }
}
