namespace TinapayanPreweigh.Domain.Entities;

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
}
