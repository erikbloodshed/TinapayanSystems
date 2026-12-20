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
    Requisitions,
    Releases,
    Returns,
    StockControl,
    Stock,
    PrintSettings,
    Departments,
    TaxingSchemes,
    MaterialTransfers,
}
