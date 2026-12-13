using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Mms;

/// <summary>
/// The item of TinapayanMMS's, and the supplier of it, that a brand price is (docs/adr/0029): kept here alone, so it stands
/// whether MMS answers or not.
/// </summary>
/// <param name="Name">The item and supplier as they were named when matched: "Flour, Swan · Mill".</param>
/// <param name="UnitSize">How many of the raw material's base units one of the item's standard units is: 1,000 g a kilogram, 50 g an egg.</param>
/// <param name="TakesPrice">Whether its price is offered from MMS; a match without it only says which item it is.</param>
public sealed record MmsMatch(int ItemId, int SupplierId, string Name, decimal UnitSize, bool TakesPrice)
{
    public const int NameMaxLength = 210;

    /// <summary>The match a saved brand price has; null for one typed by hand alone.</summary>
    public static MmsMatch? Of(RawMaterialBrandPrice price) =>
        price is { MmsItemId: { } item, MmsSupplierId: { } supplier, MmsUnitSize: { } size } ? new(item, supplier, price.MmsName ?? string.Empty, size, price.TakesMmsPrice) : null;

    public static string NameOf(MmsItem item, MmsSupplierPrice supplier) => $"{item.Name} · {supplier.Supplier}";
}
