namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A department that asks the warehouse for stock (Settings → Departments, docs/adr/0026): Production, Store, Kitchen,
/// Packaging, Utilities. A requisition names the one asking; its releases, the returns from them and their movements keep
/// it. Name unique ignoring case. One a form names can't be deleted: it's taken out of use instead.
/// </summary>
public sealed class Department
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Offered on a new requisition; one taken out of use keeps its history.</summary>
    public bool IsActive { get; set; } = true;
}
