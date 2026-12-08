namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A place the warehouse keeps stock (Settings → Locations, docs/adr/0022): the Warehouse, the Chiller, the Freezer. The
/// Warehouse is seeded (<see cref="WarehouseId"/>). Its sublocations, a shelf or a bin, are suggestions: one typed on a line
/// that isn't listed is added. A location is taken out of use, never deleted, and not while it holds stock.
/// </summary>
public sealed class Location
{
    public const int NameMaxLength = 60;

    /// <summary>The Warehouse's row, seeded.</summary>
    public const int WarehouseId = 1;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Offered on the forms; one taken out of use keeps its history.</summary>
    public bool IsActive { get; set; } = true;

    public List<Sublocation> Sublocations { get; set; } = [];
}

/// <summary>A shelf, bin or rack within a location, offered as a suggestion: unique within its location, ignoring case.</summary>
public sealed class Sublocation
{
    public const int NameMaxLength = 50;

    public int Id { get; set; }

    public int LocationId { get; set; }

    public string Name { get; set; } = string.Empty;
}
