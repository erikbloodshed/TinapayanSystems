namespace TinapayanMMS.UseCases.Production;

// What TinapayanBMS and MMS Server say to each other (docs/adr/0038): copied by hand into TinapayanBMS's
// ApplicationCore/Mms/MmsContracts.cs. Change them together. A material is TinapayanRMS's, by its id there, which MMS's item
// carries (docs/adr/0020); a quantity is in TinapayanRMS's grams for an item kept here in kilograms, and in the item's standard unit,
// which has to be TinapayanRMS's, for any other (ProductionUnits).

/// <summary>Which MMS Server this is, and the department the key asks for.</summary>
public sealed record ProductionStatus(string Name, string Version, string Department);

/// <summary>An item's stock on hand, and what's promised of it: nothing, now that requisitions are retired (docs/adr/0050).</summary>
public sealed record ProductionStock(int RmsMaterialId, string Name, string Unit, decimal InStock, decimal Promised);
