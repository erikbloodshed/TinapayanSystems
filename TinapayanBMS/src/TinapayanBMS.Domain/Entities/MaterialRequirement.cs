namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A Material Requirement (SOP-PRD-001, steps 5–6, controls C4 and C5): what a Production Schedule's revision needs of each
/// raw material, worked out from the standard recipes, then the pre-weigh department's shelf counted against it by a
/// Storekeeper, only what's in date on the production day and in good condition, and the warehouse's stock read from
/// TinapayanMMS, which keeps it and counts it. The count keeps the stock cards' balance beside it, so one that differs from
/// its card shows. The shortfall is what neither has, and is purchased in MMS. Numbered MRQ-YYYY-####; a revised schedule's requirement is worked out afresh.
/// </summary>
public sealed class MaterialRequirement
{
    public const int NumberMaxLength = 20;

    public int Id { get; set; }

    /// <summary>MRQ-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public int SavedPlanId { get; set; }

    /// <summary>The schedule's number and revision it was worked out for, as they were.</summary>
    public string ScheduleNumber { get; set; } = string.Empty;

    public int ScheduleRevision { get; set; }

    /// <summary>The production day, which a lot must still be in date on to be counted.</summary>
    public DateOnly ProductionDay { get; set; }

    public string ComputedBy { get; set; } = string.Empty;

    public DateTime ComputedAt { get; set; }

    public string? PreWeighCountedBy { get; set; }

    public DateTime? PreWeighCountedAt { get; set; }

    /// <summary>When the warehouse's stock was read from MMS; null while it hasn't been.</summary>
    public DateTime? WarehouseReadAt { get; set; }

    public uint Version { get; set; }

    public List<MaterialRequirementLine> Lines { get; set; } = [];
}

/// <summary>One raw material of a requirement: the grams needed, and pre-weigh's count beside its cards' balance, and what the warehouse has.</summary>
public sealed class MaterialRequirementLine
{
    public const int KitsMaxLength = 200;

    public int Id { get; set; }

    public int MaterialRequirementId { get; set; }

    public int SortOrder { get; set; }

    public int RmsMaterialId { get; set; }

    public string MaterialName { get; set; } = string.Empty;

    /// <summary>The groups (kits) it's weighed in: "Dry", "Wet", or both.</summary>
    public string Kits { get; set; } = string.Empty;

    public decimal RequiredGrams { get; set; }

    /// <summary>Counted on the pre-weigh shelf, excess included; null until counted.</summary>
    public decimal? PreWeighCounted { get; set; }

    /// <summary>The pre-weigh card's balance of lots in date on the production day, as the count was recorded.</summary>
    public decimal? PreWeighCard { get; set; }

    /// <summary>
    /// What the warehouse has in date on the production day and hasn't promised to another requisition, as MMS said; null until
    /// read, or when MMS has no item for the material.
    /// </summary>
    public decimal? WarehouseGrams { get; set; }
}
