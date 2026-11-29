namespace TinapayanBMS.Domain.Enums;

/// <summary>
/// The roles of SOP-PRD-001 (section 2) a member of staff holds, any number of them: an appointed alternate is given the
/// role they cover too.
/// </summary>
[Flags]
public enum StaffRoles
{
    None = 0,
    ProductionPlanner = 1 << 0,
    DryStorekeeper = 1 << 1,
    WetStorekeeper = 1 << 2,
    PurchasingAndWarehouseOfficer = 1 << 3,
    ProductionSupervisor = 1 << 4,
    QualityAssurance = 1 << 5,
    LineLead = 1 << 6,
    UpperManagement = 1 << 7,
}
