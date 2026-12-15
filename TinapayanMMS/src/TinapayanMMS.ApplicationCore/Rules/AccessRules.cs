using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// What a user may do in each area (docs/adr/0004-each-person-signs-in.md). An administrator may do everything; anyone
/// else what their rights for the area say. Edit and Approve each bring View; Approve is only for an area with an approval
/// step. The server checks these in the use cases (EnsureCan…), and the screens ask them only to grey out what can't be done.
/// TinapayanHub's, with Approve.
/// </summary>
public static class AccessRules
{
    /// <summary>
    /// The areas with an approval step: stock control's adjustments, counts and wastage. Purchase orders and requisitions have
    /// none (docs/adr/0041): an Approve stored on them from before does nothing, and isn't offered.
    /// </summary>
    public static bool HasApproval(AccessArea area) => area is AccessArea.StockControl;

    /// <summary>What each area is called on the Users tab and in a refusal.</summary>
    public static string NameOf(AccessArea area) => area switch
    {
        AccessArea.Items => "Items",
        AccessArea.Suppliers => "Suppliers",
        AccessArea.PurchaseOrders => "Purchase Orders",
        AccessArea.Receiving => "Receiving",
        AccessArea.Requisitions => "Requisitions",
        AccessArea.Releases => "Releases",
        AccessArea.Returns => "Returns",
        AccessArea.StockControl => "Stock Control",
        AccessArea.Reports => "Reports",
        AccessArea.Settings => "Settings",
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
    };

    public static bool CanView(User user, AccessArea area) => user.IsAdministrator || RightOf(user, area) is { CanView: true };

    public static bool CanEdit(User user, AccessArea area) => user.IsAdministrator || RightOf(user, area) is { CanEdit: true };

    public static bool CanApprove(User user, AccessArea area) =>
        HasApproval(area) && (user.IsAdministrator || RightOf(user, area) is { CanApprove: true });

    public static void EnsureCanView(User user, AccessArea area)
    {
        if (!CanView(user, area))
        {
            throw new NoRightException($"You don't have the right to see {NameOf(area)}. An administrator can give it in Settings → Users.");
        }
    }

    public static void EnsureCanEdit(User user, AccessArea area)
    {
        if (!CanEdit(user, area))
        {
            throw new NoRightException($"You don't have the right to change {NameOf(area)}. An administrator can give it in Settings → Users.");
        }
    }

    public static void EnsureCanApprove(User user, AccessArea area)
    {
        if (!CanApprove(user, area))
        {
            throw new NoRightException($"You don't have the right to approve in {NameOf(area)}. An administrator can give it in Settings → Users.");
        }
    }

    public static void EnsureAdministrator(User user)
    {
        if (!user.IsAdministrator)
        {
            throw new NoRightException("Only an administrator can do that.");
        }
    }

    /// <summary>
    /// <paramref name="rights"/> as they're kept: one row per area at most, Edit and Approve bringing View, Approve dropped
    /// where the area has no approval step, and an area with no right left out.
    /// </summary>
    public static List<UserAccessRight> Normalize(IEnumerable<UserAccessRight> rights) =>
        [.. rights
            .GroupBy(right => right.Area)
            .Select(area =>
            {
                var canEdit = area.Any(right => right.CanEdit);
                var canApprove = HasApproval(area.Key) && area.Any(right => right.CanApprove);
                return new UserAccessRight
                {
                    Area = area.Key,
                    CanEdit = canEdit,
                    CanApprove = canApprove,
                    CanView = canEdit || canApprove || area.Any(right => right.CanView),
                };
            })
            .Where(right => right.CanView)
            .OrderBy(right => right.Area)];

    private static UserAccessRight? RightOf(User user, AccessArea area) => user.Rights.FirstOrDefault(right => right.Area == area);
}
