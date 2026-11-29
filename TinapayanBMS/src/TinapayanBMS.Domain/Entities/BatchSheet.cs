namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A Batch Sheet (SOP-PRD-001, step 11): one batch of one mix on an approved Production Schedule, pre-numbered
/// BS-YYYY-####, issued for the pre-weigh department to weigh its kits against (the component groups: Dry, Wet, …). It
/// keeps what it was issued with, so a later revision of the schedule changes no sheet: revising voids the sheets, which
/// keep their numbers, and the new revision's are issued afresh.
/// </summary>
public sealed class BatchSheet
{
    public const int NumberMaxLength = 20;
    public const int TextMaxLength = 500;

    public int Id { get; set; }

    /// <summary>BS-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public int SavedPlanId { get; set; }

    /// <summary>The schedule's revision it was issued for.</summary>
    public int ScheduleRevision { get; set; }

    /// <summary>The mix, by RMS's id, and its name on the mixing sheet; for a made ingredient, the mix it's made from, if any.</summary>
    public int? RmsSubAssemblyId { get; set; }

    /// <summary>A made ingredient's id in RMS, for a sheet of one (a filling, a syrup); null for a mix's batch.</summary>
    public int? RmsIngredientId { get; set; }

    /// <summary>A sheet for a made ingredient the schedule's mixes take, rather than a mix's batch.</summary>
    public bool IsMadeIngredient => RmsIngredientId is not null;

    public string MixName { get; set; } = string.Empty;

    /// <summary>Which batch of the mix it is, from 1, of <see cref="BatchCount"/>.</summary>
    public int BatchNumber { get; set; }

    public int BatchCount { get; set; }

    /// <summary>The products the mix is for and the pieces each takes: "Pandesal 40g 320 pcs".</summary>
    public string ForText { get; set; } = string.Empty;

    /// <summary>The orders it serves: "SO-2001, R-77".</summary>
    public string OrdersServed { get; set; } = string.Empty;

    /// <summary>The allergens in the batch as it was issued (its ingredients', in RMS), as "Milk, Wheat"; empty for none.</summary>
    public string Allergens { get; set; } = string.Empty;

    /// <summary>The recipe versions of the products it's for, in RMS, as it was issued: "Pandesal 40g v3"; empty when RMS has none.</summary>
    public string RecipeVersion { get; set; } = string.Empty;

    /// <summary>The production date, the schedule's day.</summary>
    public DateOnly? MakeOn { get; set; }

    public DateTime IssuedAt { get; set; }

    /// <summary>When the schedule's revision voided it; null while it stands.</summary>
    public DateTime? VoidedAt { get; set; }

    /// <summary>QA's check-weigh (control C11): who, when, and whether every ingredient passed; null until checked.</summary>
    public string? CheckedBy { get; set; }

    public DateTime? CheckedAt { get; set; }

    public bool? CheckPassed { get; set; }

    /// <summary>What failed, for the kit's Storekeeper to correct or weigh again.</summary>
    public string? CheckNote { get; set; }

    /// <summary>The Production Supervisor's release of both kits to the line (control C12).</summary>
    public string? ReleasedBy { get; set; }

    public DateTime? ReleasedAt { get; set; }

    /// <summary>The Line Lead's receipt on the line (step 17).</summary>
    public string? ReceivedBy { get; set; }

    public DateTime? ReceivedAt { get; set; }

    /// <summary>PostgreSQL's xmin (SavedVersionRules): each step is refused over another PC's since.</summary>
    public uint Version { get; set; }
}
