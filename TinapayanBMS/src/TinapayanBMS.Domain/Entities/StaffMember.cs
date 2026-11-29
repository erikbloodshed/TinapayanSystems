using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// Someone who signs for a step of SOP-PRD-001 (Settings → Staff), with the roles they hold. A record signed keeps the
/// name as it was signed, so a member of staff can be renamed, made inactive or deleted without changing what they signed.
/// </summary>
public sealed class StaffMember
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    /// <summary>Required and unique, ignoring case: the name a record is signed with.</summary>
    public string Name { get; set; } = string.Empty;

    public StaffRoles Roles { get; set; }

    /// <summary>Offered to sign; one who has left is made inactive.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>PostgreSQL's xmin (SavedVersionRules).</summary>
    public uint Version { get; set; }
}
