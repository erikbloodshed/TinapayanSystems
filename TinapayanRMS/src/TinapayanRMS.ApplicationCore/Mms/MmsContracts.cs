namespace TinapayanRMS.ApplicationCore.Mms;

// What MMS Server tells of prices, copied by hand from TinapayanMMS's UseCases/Prices/PriceList.cs (its docs/adr/0039).
// Change them together.

/// <summary>Which server answered.</summary>
public sealed record MmsStatus(string Name, string Version)
{
    public const string AppName = "TinapayanMMS";
}

/// <summary>An item the warehouse has in use, its standard unit ("kg"), and what each supplier sells it at.</summary>
/// <param name="NetWeight">What one of its standard unit weighs, without what it comes in: a tin's 360 g. Null when nobody typed it there.</param>
/// <param name="Length">How long one is: a roll's 50 m. Null when nobody typed it there.</param>
public sealed record MmsItem(
    int Id, string Name, string? Category, string Unit, IReadOnlyList<MmsSupplierPrice> Suppliers, MmsMeasure? NetWeight = null, MmsMeasure? Length = null);

/// <summary>A measurement as it was typed: 360 and "g", 50 and "m".</summary>
public sealed record MmsMeasure(decimal Value, string Unit);

/// <summary>A supplier's last price for an item, before discount.</summary>
/// <param name="Pack">What it's sold in: "bag".</param>
/// <param name="PackFactor">How many of the item's standard unit one pack holds.</param>
/// <param name="Price">Per pack; null with none yet.</param>
/// <param name="VatRate">What VAT adds to it, in percent: 0 where the price has it in already, and for a supplier who isn't registered for VAT.</param>
/// <param name="PricedOn">The day it was set; null when MMS doesn't know.</param>
public sealed record MmsSupplierPrice(int SupplierId, string Supplier, string? SupplierCode, string Pack, decimal PackFactor, decimal? Price, decimal VatRate, DateOnly? PricedOn);

/// <summary>What MMS answers with a failure.</summary>
public sealed record MmsError(string Error, string Kind);
