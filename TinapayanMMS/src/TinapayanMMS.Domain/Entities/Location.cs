namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A place the warehouse keeps stock (Settings → Locations, docs/adr/0022): the Warehouse, the Chiller, the Freezer. The
/// Warehouse is seeded (<see cref="WarehouseId"/>), as the default. Its sublocations, a shelf or a bin, are suggestions: one
/// typed on a line that isn't listed is added. A location nothing uses can be deleted; one that's used is taken out of use
/// instead, and not while it holds stock.
/// </summary>
public sealed class Location
{
    public const int NameMaxLength = 60;
    public const int AddressMaxLength = 200;

    /// <summary>The Warehouse's row, seeded as the default.</summary>
    public const int WarehouseId = 1;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Where it is, for a location away from the business; empty when there's none.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>Offered on the forms; one taken out of use keeps its history.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The business's default location: where new forms start for a user without their own, and imported items are put away.
    /// Exactly one location is, and it's active.
    /// </summary>
    public bool IsDefault { get; set; }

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
