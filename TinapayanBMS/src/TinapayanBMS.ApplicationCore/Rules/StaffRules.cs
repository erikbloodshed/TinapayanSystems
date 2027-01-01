using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// The staff who sign for SOP-PRD-001's steps: a name and at least one role; and the check that whoever signs holds the
/// role the step asks for (section 2, "Who does what").
/// </summary>
public static class StaffRules
{
    /// <summary>The roles as the screens write them.</summary>
    public static IReadOnlyList<(StaffRoles Role, string Name)> RoleNames { get; } =
    [
        (StaffRoles.ProductionPlanner, "Production Planner"),
        (StaffRoles.DryStorekeeper, "Dry Storekeeper"),
        (StaffRoles.WetStorekeeper, "Wet Storekeeper"),
        (StaffRoles.PurchasingAndWarehouseOfficer, "P&W Officer"),
        (StaffRoles.ProductionSupervisor, "Production Supervisor"),
        (StaffRoles.QualityAssurance, "QA"),
        (StaffRoles.LineLead, "Line Lead"),
        (StaffRoles.UpperManagement, "Upper Management"),
    ];

    /// <summary>"Production Supervisor".</summary>
    public static string NameOf(StaffRoles role) => RoleNames.FirstOrDefault(r => r.Role == role).Name ?? role.ToString();

    /// <summary>Trims the name and refuses one that's empty or too long, or a member of staff with no role.</summary>
    public static void EnsureValid(StaffMember member)
    {
        member.Name = member.Name.Trim();
        if (member.Name.Length == 0)
        {
            throw new BusinessRuleException("Give the member of staff a name.");
        }

        if (member.Name.Length > StaffMember.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep the name to {StaffMember.NameMaxLength} characters.");
        }

        if (member.Roles == StaffRoles.None)
        {
            throw new BusinessRuleException($"Select at least one of {member.Name}'s roles.");
        }
    }

    /// <summary>
    /// Refuses a signature by <paramref name="name"/> unless they're active staff holding <paramref name="role"/>, in words
    /// that say where to set it.
    /// </summary>
    /// <param name="roleName">How to name <paramref name="role"/>, when it's more than one ("Storekeeper"); its own name by default.</param>
    public static void EnsureSigns(IEnumerable<StaffMember> staff, string? name, StaffRoles role, string what, string? roleName = null)
    {
        roleName ??= NameOf(role);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessRuleException($"Select who {what}: the {roleName}.");
        }

        var member = staff.FirstOrDefault(s => string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (member is not { IsActive: true } || (member.Roles & role) == 0)
        {
            throw new BusinessRuleException(
                $"{name.Trim()} is not an active {roleName} in Settings → Staff, so cannot sign for that. Give them the role there, or select another.");
        }
    }

    /// <summary>The active staff holding <paramref name="role"/>, by name: whom a picker offers.</summary>
    public static IReadOnlyList<string> Holding(IEnumerable<StaffMember> staff, StaffRoles role) =>
        [.. staff.Where(s => s.IsActive && (s.Roles & role) != 0).Select(s => s.Name).Order(StringComparer.CurrentCultureIgnoreCase)];
}
