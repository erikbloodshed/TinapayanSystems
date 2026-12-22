using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Presentation.Items;

/// <summary>A row of an item's Suppliers table, to read (docs/adr/0052): who it was ordered from and their last price.</summary>
/// <param name="Vat">How the price stands to VAT: as their last order had it, else as their taxing scheme says; null with no price.</param>
public sealed record CatalogRow(string Supplier, decimal? LastPrice, VatType? Vat);
