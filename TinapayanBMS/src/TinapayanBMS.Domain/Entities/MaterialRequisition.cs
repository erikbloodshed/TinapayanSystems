namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A Material Requisition &amp; Transfer slip (SOP-PRD-001, steps 11–13, controls C9 and C10): for an approved schedule's
/// production day, each raw material's grams needed, how much the pre-weigh department's stock covers, and how much must
/// come from the warehouse, which TinapayanMMS keeps. It's sent there under an id made here (<see cref="SourceId"/>), and
/// takes the number MMS gives it, MRS-YYYY-####; MMS's people approve it and release its lots, and a Storekeeper counts each
/// in at pre-weigh, onto its cards. A slip pre-weigh covers in full isn't sent, and has no number.
/// </summary>
public sealed class MaterialRequisition
{
    public const int NumberMaxLength = 20;
    public const int ShiftMaxLength = 40;
    public const int SheetsMaxLength = 500;
    public const int StatusMaxLength = 20;
    public const int ReasonMaxLength = 300;
    public const int DecidedByMaxLength = 100;

    public int Id { get; set; }

    /// <summary>The id it's sent to MMS under, so sending it again after a lost answer files nothing more.</summary>
    public Guid SourceId { get; set; }

    /// <summary>MMS's number for it, MRS-YYYY-####; null until MMS has it, or when nothing is asked of the warehouse.</summary>
    public string? Number { get; set; }

    public int SavedPlanId { get; set; }

    public string ScheduleNumber { get; set; } = string.Empty;

    public int ScheduleRevision { get; set; }

    public DateOnly ProductionDay { get; set; }

    public string? Shift { get; set; }

    /// <summary>The Batch Sheets it covers, as issued: "BS-2026-0001 to BS-2026-0005".</summary>
    public string SheetNumbers { get; set; } = string.Empty;

    public string RequestedBy { get; set; } = string.Empty;

    public DateTime RequestedAt { get; set; }

    /// <summary>Where it is in MMS, as last read (MmsRequisitionStatus, by name); null while it hasn't been sent.</summary>
    public string? WarehouseStatus { get; set; }

    /// <summary>Why MMS rejected it, closed it short or cancelled it.</summary>
    public string? WarehouseReason { get; set; }

    /// <summary>Who decided it in MMS.</summary>
    public string? DecidedBy { get; set; }

    /// <summary>When MMS last said how it stands.</summary>
    public DateTime? WarehouseReadAt { get; set; }

    /// <summary>The <see cref="SourceId"/> of the slip issued in its place: a revision's, or one after it was rejected or closed short; null while it's the schedule's own.</summary>
    public Guid? ReplacedBy { get; set; }

    public uint Version { get; set; }

    public List<MaterialRequisitionLine> Lines { get; set; } = [];

    /// <summary>The lots the warehouse released against it, and what was counted in of each.</summary>
    public List<MaterialRequisitionRelease> Releases { get; set; } = [];
}

/// <summary>One raw material of a requisition: needed, taken from pre-weigh's stock, and to come from the warehouse.</summary>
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

    /// <summary>What the warehouse approved of it; null until it has, and for what isn't asked of it.</summary>
    public decimal? ApprovedGrams { get; set; }
}

/// <summary>
/// One lot the warehouse released against a requisition (a line of MMS's release, by its id there), and the grams a Storekeeper
/// counted in at pre-weigh. What wasn't there goes back to MMS as a draft return, under <see cref="ReturnId"/>.
/// </summary>
public sealed class MaterialRequisitionRelease
{
    public const int LocationNameMaxLength = 60;

    public int Id { get; set; }

    public int MaterialRequisitionId { get; set; }

    public int MmsReleaseLineId { get; set; }

    /// <summary>MMS's release, MIS-YYYY-####.</summary>
    public string ReleaseNumber { get; set; } = string.Empty;

    public DateOnly ReleasedOn { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    /// <summary>Where in the warehouse it was released from.</summary>
    public string LocationName { get; set; } = string.Empty;

    public string Lot { get; set; } = string.Empty;

    /// <summary>StockMovement.NoExpiry for a material MMS doesn't track it for.</summary>
    public DateOnly Expiry { get; set; }

    public decimal ReleasedGrams { get; set; }

    /// <summary>What the Storekeeper counted in; null until counted in.</summary>
    public decimal? CountedInGrams { get; set; }

    public string? CountedInBy { get; set; }

    public DateTime? CountedInAt { get; set; }

    /// <summary>The id what wasn't there is told to MMS under, one for all a count-in found short; null when all of it was.</summary>
    public Guid? ReturnId { get; set; }

    /// <summary>When MMS was told; null until it has been.</summary>
    public DateTime? ReturnSentAt { get; set; }
}
