namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A store whose orders reach Production through the Main Store (SOP-PRD-001), the Main Store among them. Can't be
/// deleted while it has orders: untick Active and it's no longer offered.
/// </summary>
public sealed class Store
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    /// <summary>Required and unique, ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    /// <summary>PostgreSQL's xmin (SavedVersionRules).</summary>
    public uint Version { get; set; }
}
