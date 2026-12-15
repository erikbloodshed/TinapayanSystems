using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A material requisition, MRS (the Requisitions screen, docs/adr/0024): a department (production, the store, the kitchen,
/// docs/adr/0026) asks the warehouse for stock on its paper slip, and the warehouse types it in as it releases it
/// (docs/adr/0041). A draft until it's released in full, which numbers it, in one go: no approval, no part release.
/// </summary>
public sealed class Requisition
{
    public const int ReasonMaxLength = 300;
    public const int RemarksMaxLength = 500;
    public const int SlipNumberMaxLength = 30;

    public int Id { get; set; }

    /// <summary>MRS-YYYY-####, given as it's released; null for a draft.</summary>
    public string? Number { get; set; }

    /// <summary>The number on the department's paper slip, as it's written there; null when it has none.</summary>
    public string? SlipNumber { get; set; }

    /// <summary>
    /// The id another app gave it as it sent it (docs/adr/0038), so the same one sent twice is filed once; null for one raised here.
    /// </summary>
    public Guid? SourceId { get; set; }

    public RequisitionStatus Status { get; set; }

    public DateOnly RequestedOn { get; set; }

    /// <summary>The day production needs it: a release takes only lots still in date then (docs/adr/0023).</summary>
    public DateOnly NeededOn { get; set; }

    /// <summary>The department asking for it (Settings → Departments).</summary>
    public int DepartmentId { get; set; }

    /// <summary>Where it's released from, as a rule: a release looks there first.</summary>
    public int IssueFromLocationId { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    /// <summary>Why it was closed short or cancelled, from before requisitions were released in one go.</summary>
    public string? Reason { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<RequisitionLine> Lines { get; set; } = [];
}

/// <summary>A requisition's line: an item in one of its units, what was asked, and what's been released.</summary>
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

    /// <summary>What the releases have taken against it, in standard units.</summary>
    public decimal ReleasedStandardQuantity { get; set; }
}
