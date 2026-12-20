namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A department the warehouse hands materials to (Settings → Departments, docs/adr/0026): Production, Store, Kitchen,
/// Packaging, Utilities. A material transfer names the one it goes to, a return to storage the one it comes back from,
/// and their movements keep it. Name unique ignoring case. One a form names can't be deleted: it's taken out of use instead.
/// </summary>
public sealed class Department
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Offered on a new transfer or return; one taken out of use keeps its history.</summary>
    public bool IsActive { get; set; } = true;
}
