namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A Material Requisition &amp; Transfer slip (SOP-PRD-001, steps 11–13, controls C9 and C10): for an approved schedule's
/// production day, each raw material's grams needed, how much the pre-weigh department's stock covers, and how much must
/// come from primary storage. The P&amp;W Officer releases it, earliest expiry first, onto the slip and off primary
/// storage's cards; a Storekeeper counts it in at pre-weigh, onto its cards. Numbered MRS-YYYY-####.
/// </summary>
public sealed class MaterialRequisition
{
    public const int NumberMaxLength = 20;
    public const int ShiftMaxLength = 40;
    public const int SheetsMaxLength = 500;

    public int Id { get; set; }

    /// <summary>MRS-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public int SavedPlanId { get; set; }

    public string ScheduleNumber { get; set; } = string.Empty;

    public int ScheduleRevision { get; set; }

    public DateOnly ProductionDay { get; set; }

    public string? Shift { get; set; }

    /// <summary>The Batch Sheets it covers, as issued: "BS-2026-0001 to BS-2026-0005".</summary>
    public string SheetNumbers { get; set; } = string.Empty;

    public string RequestedBy { get; set; } = string.Empty;

    public DateTime RequestedAt { get; set; }

    public string? ReleasedBy { get; set; }

    public DateTime? ReleasedAt { get; set; }

    public string? CountedInBy { get; set; }

    public DateTime? CountedInAt { get; set; }

    public uint Version { get; set; }

    public List<MaterialRequisitionLine> Lines { get; set; } = [];

    /// <summary>The lots released against it, earliest expiry first, and what was counted in of each.</summary>
    public List<MaterialRequisitionRelease> Releases { get; set; } = [];
}

/// <summary>One raw material of a requisition: needed, taken from pre-weigh's stock, and to transfer from primary storage.</summary>
public sealed class MaterialRequisitionLine
{
    public int Id { get; set; }

    public int MaterialRequisitionId { get; set; }

    public int SortOrder { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    public string Kits { get; set; } = string.Empty;

    public decimal NeededGrams { get; set; }

    public decimal FromPreWeighGrams { get; set; }

    public decimal ToTransferGrams { get; set; }
}

/// <summary>One lot released from a primary storage location against a requisition, and the grams counted in at pre-weigh.</summary>
public sealed class MaterialRequisitionRelease
{
    public int Id { get; set; }

    public int MaterialRequisitionId { get; set; }

    public int SortOrder { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    public int LocationId { get; set; }

    /// <summary>The location's name as it was released from.</summary>
    public string LocationName { get; set; } = string.Empty;

    public string Lot { get; set; } = string.Empty;

    public DateOnly Expiry { get; set; }

    public decimal ReleasedGrams { get; set; }

    /// <summary>What the Storekeeper counted in; null until counted in.</summary>
    public decimal? CountedInGrams { get; set; }
}
