namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A production plan saved on the Plan screen (2026-10-31, when planning moved here from TinapayanRMS): the products to
/// make and how many, under a name to open again, and once it's baked, what was made and left over.
/// </summary>
public sealed class SavedPlan
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime SavedAt { get; set; }

    /// <summary>The day it's for, when it has one.</summary>
    public DateOnly? MakeOn { get; set; }

    /// <summary>Its mixes are rounded up to half batches rather than whole ones.</summary>
    public bool HalfBatches { get; set; }

    /// <summary>PostgreSQL's xmin: a save over another PC's change since this one was read is refused.</summary>
    public uint Version { get; set; }

    public List<SavedPlanLine> Lines { get; set; } = [];

    /// <summary>
    /// The accepted orders it's made from (SOP-PRD-001, step 5): a plan with orders is a Production Schedule, numbered,
    /// approved by the Production Supervisor before anything is transferred or weighed (step 10, control C8).
    /// </summary>
    public List<SavedPlanOrder> Orders { get; set; } = [];

    /// <summary>A Production Schedule's number, PS-YYYY-####, given as it's first saved with orders.</summary>
    public string? ScheduleNumber { get; set; }

    /// <summary>A Production Schedule's revision: 0 as first approved, one more each time it's revised.</summary>
    public int Revision { get; set; }

    /// <summary>Who drafted the schedule: the Production Planner.</summary>
    public string? PreparedBy { get; set; }

    /// <summary>Who approved the schedule: the Production Supervisor; null while it's a draft.</summary>
    public string? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    /// <summary>A Production Schedule: a plan made from orders.</summary>
    public bool IsSchedule => ScheduleNumber is not null || Orders.Count > 0;
}

/// <summary>An accepted order a plan is made from. An order is on one plan at most.</summary>
public sealed class SavedPlanOrder
{
    public int SavedPlanId { get; set; }

    public int ProductionOrderId { get; set; }
}

/// <summary>
/// A pre-numbered form's series (SOP-PRD-001, section 5): the next number of a year's Production Schedules (PS) or Batch
/// Sheets (BS). Numbers are issued in sequence with no gaps: one is taken in the same transaction as the record it's for.
/// </summary>
public sealed class FormSeries
{
    public const int SeriesMaxLength = 4;

    public string Series { get; set; } = string.Empty;

    public int Year { get; set; }

    public int Next { get; set; } = 1;
}
