namespace TinapayanMMS.Domain.Enums;

/// <summary>
/// The parts of MMS a user's rights are given for (docs/adr/0004-each-person-signs-in.md): each View, Edit, and, where the
/// area has an approval step, Approve. Users are the administrators' alone, and take no right of their own.
/// </summary>
public enum AccessArea
{
    Items,
    Suppliers,
    PurchaseOrders,
    Receiving,
    MaterialTransfers,
    Requisitions,
    Releases,
    Returns,
    StockControl,
    Reports,
    Settings,
}
