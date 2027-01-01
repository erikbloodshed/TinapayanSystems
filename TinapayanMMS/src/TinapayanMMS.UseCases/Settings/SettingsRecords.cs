using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.UseCases.Settings;

/// <summary>A unit of measure as Settings lists and saves it.</summary>
public sealed record UnitOfMeasureDetail(int Id, string Name, string Abbreviation);

/// <summary>An item category as Settings lists and saves it.</summary>
public sealed record CategoryDetail(int Id, string Name);

/// <summary>
/// A location as Settings lists and saves it, with its sublocations in the order typed, its address, and whether it's the
/// business's default (exactly one is).
/// </summary>
public sealed record LocationDetail(int Id, string Name, bool IsActive, IReadOnlyList<string> Sublocations, string Address = "", bool IsDefault = false);

/// <summary>A stored location as the forms and Settings pick from it.</summary>
internal static class LocationDetails
{
    public static LocationDetail Of(Location location) => new(
        location.Id, location.Name, location.IsActive, [.. location.Sublocations.OrderBy(s => s.Id).Select(s => s.Name)], location.Address, location.IsDefault);
}

/// <summary>A department as Settings lists and saves it, and a material transfer or a return picks from it (docs/adr/0026).</summary>
public sealed record DepartmentDetail(int Id, string Name, bool IsActive);

/// <summary>
/// A taxing scheme as Settings lists and saves it, and a supplier and a purchase order pick from it (docs/adr/0042): its
/// name, the tax's name and its rate, a percentage.
/// </summary>
public sealed record TaxingSchemeDetail(int Id, string Name, string TaxName, decimal Rate, bool IsActive)
{
    /// <summary>A stored scheme.</summary>
    internal static TaxingSchemeDetail Of(TaxingScheme scheme) => new(scheme.Id, scheme.Name, scheme.TaxName, scheme.Rate, scheme.IsActive);
}

/// <summary>Settings → Stock and Purchasing.</summary>
/// <param name="Receiving">Which fields a purchase order's Receive tab, a return's lines and an item's Storage table ask for.</param>
/// <param name="AllowsNegativeStock">A posting may take an item's level below 0 at a place (docs/adr/0022); off as a new business starts.</param>
public sealed record StoresSettingsDetail(ReceivingFields Receiving, bool AllowsNegativeStock);

/// <summary>
/// Which fields a purchase order's Receive tab, a return's lines and an item's Storage table ask for (Settings → Stock and
/// Purchasing): each one off is a column they don't show, and takes what it would start with.
/// </summary>
public sealed record ReceivingFields(bool Sublocation)
{
    /// <summary>What a new business starts with: no Sublocation column.</summary>
    public static ReceivingFields Default { get; } = new(false);

    internal static ReceivingFields Of(StoresSettings settings) => new(settings.ReceivesSublocation);
}

/// <summary>A table's Save: the rows added and changed, and the ids of those removed, written in one go.</summary>
public sealed record LookupTableChanges<TItem>(IReadOnlyList<TItem> Added, IReadOnlyList<TItem> Updated, IReadOnlyList<int> Deleted)
    where TItem : class
{
    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Deleted.Count == 0;
}
