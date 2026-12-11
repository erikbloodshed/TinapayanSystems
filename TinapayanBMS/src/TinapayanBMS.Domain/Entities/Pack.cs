using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// One weighed pack: one component group of one batch of one mix ("Pandesal Dough, batch 1 of 2, Dry"). It keeps a copy
/// of the mix's name and the lines it was weighed from, so it reads the same whatever happens to the recipe in RMS
/// afterwards, and with RMS not running. Its Id is the number on its label.
/// </summary>
public sealed class Pack
{
    public const int NameMaxLength = 200;

    public const int DiscardReasonMaxLength = 200;

    public int Id { get; set; }

    public int PrepSessionId { get; set; }

    public PrepSession? PrepSession { get; set; }

    /// <summary>The RMS sub-assembly the mix is; for a made ingredient, the one it's made from.</summary>
    public int? RmsSubAssemblyId { get; set; }

    /// <summary>As RMS's plan names it: "Pandesal Dough", "Sweet Dough + Ube Flavour", "Custard".</summary>
    public string MixName { get; set; } = string.Empty;

    /// <summary>The Batch Sheet it was weighed against (Prepare from a schedule); null for a pack weighed otherwise.</summary>
    public int? BatchSheetId { get; set; }

    /// <summary>
    /// A fingerprint of its RMS mix's recipe as it was weighed (MixFingerprints): the Packs screen tells when the mix has
    /// changed since. Null for a pack weighed before they were kept.
    /// </summary>
    public string? RecipeFingerprint { get; set; }

    /// <summary>The Storekeeper who weighed it, a Batch Sheet's kit (step 14); null until recorded.</summary>
    public string? WeighedBy { get; set; }

    /// <summary>The Batch Sheet, read with the packs for its number.</summary>
    public BatchSheet? BatchSheet { get; set; }

    /// <summary>The mix's role in RMS (Dough, Filling, …), or "Made ingredient".</summary>
    public string RoleName { get; set; } = string.Empty;

    /// <summary>Which batch of the session's batches of the mix, from 1.</summary>
    public int BatchNumber { get; set; }

    /// <summary>How much of a batch it's for: 1, or 0.5 for a half batch.</summary>
    public decimal BatchFraction { get; set; } = 1m;

    /// <summary>Null once its group is deleted; <see cref="GroupName"/> still says which it was.</summary>
    public int? GroupId { get; set; }

    public ComponentGroup? Group { get; set; }

    public string GroupName { get; set; } = string.Empty;

    /// <summary>Its lines' grams added up.</summary>
    public decimal TotalGrams { get; set; }

    public DateTime PreparedAt { get; set; }

    /// <summary>When it should be used by: its group's use-by hours after it was weighed; null when the group has none.</summary>
    public DateTime? UseBy { get; set; }

    public PackStatus Status { get; set; }

    /// <summary>When it was used or discarded; null while it's on hand.</summary>
    public DateTime? ClosedAt { get; set; }

    public string? DiscardReason { get; set; }

    /// <summary>PostgreSQL's xmin: a change saved over another PC's change since this one was read is refused.</summary>
    public uint Version { get; set; }

    public List<PackLine> Lines { get; set; } = [];
}
