namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A component group a mix's ingredients are weighed out into, each group its own pack: Main (flour, water, yeast), Dry,
/// Wet, or any the business adds. Main, Dry and Wet are seeded; all three can be renamed or deleted.
/// </summary>
public sealed class ComponentGroup
{
    public const int NameMaxLength = 50;

    public int Id { get; set; }

    /// <summary>Required and unique, ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The order the groups come in on a weighing sheet and a mix's packs.</summary>
    public int SortOrder { get; set; }

    /// <summary>How long a pack of this group keeps once weighed, in hours; null when it doesn't run out.</summary>
    public int? UseByHours { get; set; }

    /// <summary>
    /// PostgreSQL's xmin: the version a form opened, so a save over one made since, on another PC or in another tab, is
    /// refused (SavedVersionRules).
    /// </summary>
    public uint Version { get; set; }
}
