namespace TinapayanMMS.UseCases.Changes;

/// <summary>
/// What kind of record changed (docs/adr/0005-live-changes-over-signalr.md): each screen reloads on the areas it shows.
/// Within /api/v1 an area is added, never renamed or removed.
/// </summary>
public enum ChangeArea
{
    Users,
    ServerSettings,
    UnitsOfMeasure,
    Categories,
    Locations,
    StoresSettings,
    Suppliers,
    Items,
    PurchaseOrders,
    Receiving,

    /// <summary>Retired with the requisitions and releases (docs/adr/0050): never sent now, kept for /api/v1. Material transfers are <see cref="MaterialTransfers"/>.</summary>
    Requisitions,

    /// <inheritdoc cref="Requisitions"/>
    Releases,

    Returns,
    StockControl,
    Stock,
    PrintSettings,
    Departments,
    TaxingSchemes,
    MaterialTransfers,
}
