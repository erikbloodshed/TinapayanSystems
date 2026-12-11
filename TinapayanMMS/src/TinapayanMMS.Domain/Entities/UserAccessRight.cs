using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A user's rights in one area (docs/adr/0004): View, Edit (which brings View) and Approve (which brings View, and only
/// where the area has an approval step: AccessRules.HasApproval). An area with no row is no right at all.
/// </summary>
public sealed class UserAccessRight
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public AccessArea Area { get; set; }

    public bool CanView { get; set; }

    public bool CanEdit { get; set; }

    public bool CanApprove { get; set; }
}
