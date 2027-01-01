using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A key another of the business's apps connects with (docs/adr/0038, Settings → Connected Applications): TinapayanBMS, to ask for production's
/// materials, or TinapayanRMS, to read prices (docs/adr/0039). Only its SHA-256 is kept, so the key itself shows once, as it's
/// made. What production files with it is raised by its user, one of its own with no more rights than that needs, for its
/// department; a key that only reads has neither. Removed, it opens nothing.
/// </summary>
public sealed class AppKey
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    /// <summary>Which app has it: "TinapayanBMS". Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The key's SHA-256.</summary>
    public byte[] KeyHash { get; set; } = [];

    public AppKeyUse Opens { get; set; }

    public int? UserId { get; set; }

    public User? User { get; set; }

    public int? DepartmentId { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>When it was last used, to about a minute; null when it never was.</summary>
    public DateTime? LastUsedAt { get; set; }
}
