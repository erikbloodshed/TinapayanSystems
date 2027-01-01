using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// What a user may do in each area (docs/adr/0004-each-person-signs-in.md). An administrator may do everything; anyone
/// else what their rights for the area say. Edit brings View. Nothing waits for an approval, so there's no Approve right
/// (docs/adr/0041). The server checks these in the use cases (EnsureCan…), and the screens ask them only to grey out what
/// can't be done.
/// </summary>
public static class AccessRules
{
    /// <summary>What each area is called on the Users tab and in a refusal.</summary>
    public static string NameOf(AccessArea area) => area switch
    {
        AccessArea.Items => "Items",
        AccessArea.Suppliers => "Suppliers",
        AccessArea.PurchaseOrders => "Purchase Orders",
        AccessArea.Receiving => "Receiving",
        AccessArea.MaterialTransfers => "Material Transfers",
        AccessArea.Returns => "Returns",
        AccessArea.StockControl => "Stock Control",
        AccessArea.Reports => "Reports",
        AccessArea.Settings => "Settings",
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
    };

    public static bool CanView(User user, AccessArea area) => user.IsAdministrator || RightOf(user, area) is { CanView: true };

    public static bool CanEdit(User user, AccessArea area) => user.IsAdministrator || RightOf(user, area) is { CanEdit: true };

    public static void EnsureCanView(User user, AccessArea area)
    {
        if (!CanView(user, area))
        {
            throw new NoRightException($"You do not have the right to see {NameOf(area)}. An administrator can give it in Settings → Users.");
        }
    }

    public static void EnsureCanEdit(User user, AccessArea area)
    {
        if (!CanEdit(user, area))
        {
            throw new NoRightException($"You do not have the right to change {NameOf(area)}. An administrator can give it in Settings → Users.");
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
    /// <paramref name="rights"/> as they're kept: one row per area at most, Edit bringing View, and an area with no right left
    /// out.
    /// </summary>
    public static List<UserAccessRight> Normalize(IEnumerable<UserAccessRight> rights) =>
        [.. rights
            .GroupBy(right => right.Area)
            .Select(area =>
            {
                var canEdit = area.Any(right => right.CanEdit);
                return new UserAccessRight { Area = area.Key, CanEdit = canEdit, CanView = canEdit || area.Any(right => right.CanView) };
            })
            .Where(right => right.CanView)
            .OrderBy(right => right.Area)];

    // A user's right for the area: one row, or, as rows kept for two retired areas read as one (Requisitions and Releases as
    // Material Transfers, docs/adr/0050), all of its rows together, Edit bringing View; none, no right.
    private static UserAccessRight? RightOf(User user, AccessArea area) =>
        Normalize(user.Rights.Where(right => right.Area == area)).FirstOrDefault();
}
