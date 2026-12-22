namespace TinapayanMMS.Presentation.Items;

/// <summary>A row of an item's Suppliers table, to read (docs/adr/0053): who it came from and what one last cost, any VAT in it.</summary>
public sealed record CatalogRow(string Supplier, decimal? LastPrice);
