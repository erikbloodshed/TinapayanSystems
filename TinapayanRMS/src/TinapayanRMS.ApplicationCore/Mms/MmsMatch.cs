using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Mms;

/// <summary>What says how much of a material one of an MMS item's units is, when TinapayanMMS does.</summary>
public enum MmsSizeSource
{
    /// <summary>The unit itself: a kilogram is 1,000 g.</summary>
    Unit,

    /// <summary>The item's net weight there.</summary>
    NetWeight,

    /// <summary>The item's length there.</summary>
    Length,
}

/// <summary>How many of the material's base units one of an MMS item's units is, and what says so.</summary>
public readonly record struct MmsUnitSize(decimal Size, MmsSizeSource From);

/// <summary>
/// The item of TinapayanMMS's, and the supplier of it, that a brand price is (docs/adr/0029): kept here alone, so it stands
/// whether MMS answers or not.
/// </summary>
/// <param name="Name">The item and supplier as they were named when matched: "Flour, Swan · Mill".</param>
/// <param name="Unit">The unit the item was counted in when matched ("kg"), which the size is of: an item counted in another since has to be matched again.</param>
/// <param name="UnitSize">How many of the raw material's base units one of the item's standard units is: 1,000 g a kilogram, 50 g an egg.</param>
/// <param name="TakesPrice">Whether its price is offered from MMS; a match without it only says which item it is.</param>
public sealed record MmsMatch(int ItemId, int SupplierId, string Name, string Unit, decimal UnitSize, bool TakesPrice)
{
    public const int NameMaxLength = 210;
    public const int UnitMaxLength = 20;

    /// <summary>The match a saved brand price has; null for one typed by hand alone.</summary>
    public static MmsMatch? Of(RawMaterialBrandPrice price) =>
        price is { MmsItemId: { } item, MmsSupplierId: { } supplier, MmsUnitSize: { } size } ? new(item, supplier, price.MmsName ?? string.Empty, price.MmsUnit ?? string.Empty, size, price.TakesMmsPrice) : null;

    public static string NameOf(MmsItem item, MmsSupplierPrice supplier) => $"{item.Name} · {supplier.Supplier}";
}
