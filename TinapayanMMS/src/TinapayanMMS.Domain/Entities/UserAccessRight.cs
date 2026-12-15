using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A user's rights in one area (docs/adr/0004): View, and Edit, which brings View. An area with no row is no right at all.
/// There's no Approve: nothing waits for an approval (docs/adr/0041).
/// </summary>
public sealed class UserAccessRight
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public AccessArea Area { get; set; }

    public bool CanView { get; set; }

    public bool CanEdit { get; set; }
}
