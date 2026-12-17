using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>A place stock is kept: a location and a sublocation ('' for none).</summary>
public sealed record StockPlace(int LocationId, string Sublocation);

/// <summary>
/// One movement to post (docs/adr/0022): an item's lot, how much (above 0, standard units), from a place (none: from
/// outside) to a place (none: it left), by which form; a release and a return to stores name the department.
/// </summary>
public sealed record StockPosting(
    StockMovementType Type, int ItemId, int LotId, decimal Quantity, StockPlace? From, StockPlace? To,
    string FormType, int FormId, string FormNumber, int? DepartmentId = null, string? Remarks = null);

/// <summary>
/// The only writer of stock levels and movements (docs/adr/0022), in the saving use case's transaction: it locks the items'
/// rows in id order, refuses a level below 0 naming the item, lot and place, and remembers a new sublocation.
/// </summary>
public interface IStockPoster
{
    /// <summary>The lot of <paramref name="itemId"/> with the number and expiry, made when there's none (docs/adr/0023).</summary>
    Task<int> LotForAsync(int itemId, string lotNumber, DateOnly? expiry, DateOnly receivedOn, int? supplierId, CancellationToken cancellationToken);

    Task PostAsync(IReadOnlyList<StockPosting> postings, int userId, CancellationToken cancellationToken);

    /// <summary>
    /// The item's levels and movements multiplied by <paramref name="perOld"/>, as its standard unit changes (docs/adr/0044),
    /// its row locked first. What's multiplied is checked first (IStandardUnitConversion), so it stays exact.
    /// </summary>
    Task RescaleAsync(int itemId, decimal perOld, CancellationToken cancellationToken);
}

/// <summary>
/// An item's records as its standard unit changes (docs/adr/0044): every quantity kept in standard units, and
/// every line's factor, multiplied by how many of the new unit one of the old is, in the saving use case's transaction.
/// </summary>
public interface IStandardUnitConversion
{
    /// <summary>Whether anything holds a figure in the item's standard unit: a movement or a line of any form.</summary>
    Task<bool> HasRecordsAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the item's row, refuses the change when one of its figures (its stock's too) wouldn't convert exactly, naming
    /// it (UnitConversionRules.EnsureConverts), then multiplies its forms' lines and marks each form holding one saved now,
    /// so a copy open elsewhere is refused at Save. Its stock is StockPoster's to multiply.
    /// </summary>
    Task ConvertAsync(StandardUnitChange change, CancellationToken cancellationToken);
}

/// <summary>A numbered form's numbers (docs/adr/0024): the next of a series in a year, taken under the series' row lock.</summary>
public interface IFormNumberSource
{
    Task<string> TakeNumberAsync(string series, int year, CancellationToken cancellationToken);
}

/// <summary>A lot's stock at a place, as the item's Stock tab and a return's lot pickers list it.</summary>
public sealed record LotAtPlace(int ItemId, int LotId, string LotNumber, DateOnly? ExpiryDate, DateOnly ReceivedOn, int LocationId, string Location, string Sublocation, decimal Quantity);

/// <summary>
/// A movement of an item, as its stock card lists it, with the form that made it, and the purchase order an RR or RTV was
/// made on (docs/adr/0027).
/// </summary>
public sealed record ItemMovement(
    long Id, DateTime OccurredAt, StockMovementType Type, string LotNumber, decimal Quantity, string? From, string? To,
    string FormType, int FormId, string FormNumber, string? Department, string UserName, int? PurchaseOrderId = null);

/// <summary>Stock as the screens read it.</summary>
public interface IStockReads
{
    /// <summary>The item's lots with stock, by place, earliest expiry first.</summary>
    Task<IReadOnlyList<LotAtPlace>> LotsOfAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>The item's movements, oldest first.</summary>
    Task<IReadOnlyList<ItemMovement>> MovementsOfAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>Every lot with stock, of every item, at its place: what a return to the supplier picks from.</summary>
    Task<IReadOnlyList<LotAtPlace>> AllLotsAsync(CancellationToken cancellationToken);

    /// <summary>Every item's stock on hand, in standard units.</summary>
    Task<IReadOnlyDictionary<int, decimal>> OnHandAsync(CancellationToken cancellationToken);

    /// <summary>Whether any stock is at the location: it then stays in use (docs/adr/0022).</summary>
    Task<bool> HoldsStockAsync(int locationId, CancellationToken cancellationToken);

    /// <summary>The lots named, stock or none: a return to stores names the lots its releases took.</summary>
    Task<IReadOnlyDictionary<int, StockLot>> LotsByIdAsync(IReadOnlyCollection<int> lotIds, CancellationToken cancellationToken);
}

/// <summary>The receiving reports.</summary>
public interface IReceiptRepository
{
    Task<IReadOnlyList<Receipt>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The receipt with its lines, in order.</summary>
    Task<Receipt?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>Adds a draft, or writes over the saved one with its id, its lines whole; its id.</summary>
    Task<int> SaveAsync(Receipt receipt, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>The lots the posted lines made, and their lot numbers as posted.</summary>
    Task SetLineLotsAsync(IReadOnlyList<(int LineId, int LotId, string LotNumber)> lots, CancellationToken cancellationToken);

    /// <summary>The items' last supplier, set as a receipt is posted.</summary>
    Task SetLastSupplierAsync(IEnumerable<int> itemIds, int supplierId, CancellationToken cancellationToken);

    /// <summary>The receipts against a purchase order, its draft among them, each with its lines in order; oldest first.</summary>
    Task<IReadOnlyList<Receipt>> OfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks a posted receipt voided, by whom and now, its lines left as they are: reopening its order did (docs/adr/0024).
    /// </summary>
    Task VoidAsync(int id, int userId, CancellationToken cancellationToken);

    /// <summary>
    /// Each posted line's price, of one of its unit, as its purchase order's line was repriced after it came (docs/adr/0043):
    /// the line's other figures, and the stock it moved, left as they are; its receipt stamped as changed now.
    /// </summary>
    Task SetLinePricesAsync(IReadOnlyList<(int LineId, decimal UnitPrice)> prices, CancellationToken cancellationToken);

    /// <summary>
    /// The lines of voided receipts naming <paramref name="orderLineIds"/> no longer name them, each receipt changed stamped as
    /// changed now: purchase order lines taken away, or given another item, once Reopen voided what came on them
    /// (docs/adr/0043). The lines keep their item, what came and its lot. The receipts changed.
    /// </summary>
    Task<IReadOnlyList<int>> ReleaseOrderLinesAsync(IReadOnlyCollection<int> orderLineIds, CancellationToken cancellationToken);
}

/// <summary>The purchase orders, each written with its lines, which keep their ids: a receipt's lines refer to them.</summary>
public interface IPurchaseOrderRepository
{
    Task<IReadOnlyList<PurchaseOrder>> ListAsync(CancellationToken cancellationToken);

    Task<PurchaseOrder?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>Adds the order, or writes over the saved one: lines with an id updated, new ones added, the rest deleted. Its id.</summary>
    Task<int> SaveAsync(PurchaseOrder order, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>What's on order of each item, in standard units: open orders' lines not yet come.</summary>
    Task<IReadOnlyDictionary<int, decimal>> OnOrderAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Each item's line on the latest order placed with it (placed, received or completed), the last such line on that
    /// order; a line given free passed over.
    /// </summary>
    Task<IReadOnlyList<PurchaseOrderLine>> LastOrderedLinesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Locks the order's row until the transaction ends (FOR UPDATE): its steps and receiving on it take it first, so two
    /// receipts at once can't both count against what's still to come (docs/adr/0027).
    /// </summary>
    Task LockAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Moves what came against the order to the supplier it's now with (docs/adr/0043): its receipts and returns, drafts,
    /// posted and voided, each stamped as changed now; each lot that only its receipts name while the lot is still
    /// <paramref name="fromSupplierId"/>'s; and each item's last supplier, while it's still that one and the item's latest
    /// posted receipt is the order's. The items whose last supplier moved.
    /// </summary>
    Task<IReadOnlyList<int>> MoveToSupplierAsync(int id, int fromSupplierId, int toSupplierId, CancellationToken cancellationToken);
}

/// <summary>The returns to suppliers.</summary>
public interface ISupplierReturnRepository
{
    Task<IReadOnlyList<SupplierReturn>> ListAsync(CancellationToken cancellationToken);

    Task<SupplierReturn?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>The returns made on a purchase order's Return tab, drafts and posted, oldest first, each with its lines.</summary>
    Task<IReadOnlyList<SupplierReturn>> OfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken);

    /// <summary>
    /// What posted returns made with no order took back of each of <paramref name="lotIds"/>, in standard units: before
    /// orders had a Return tab, an order's goods went back so.
    /// </summary>
    Task<IReadOnlyDictionary<int, decimal>> ReturnedWithNoOrderAsync(IReadOnlyCollection<int> lotIds, CancellationToken cancellationToken);

    /// <summary>Adds a draft, or writes over the saved one, its lines whole; its id.</summary>
    Task<int> SaveAsync(SupplierReturn supplierReturn, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Marks a posted return voided, by whom and now, its lines left as they are: reopening its order did.</summary>
    Task VoidAsync(int id, int userId, CancellationToken cancellationToken);
}

/// <summary>The requisitions, each written with its lines, which keep their ids: a release's lines refer to them.</summary>
public interface IRequisitionRepository
{
    Task<IReadOnlyList<Requisition>> ListAsync(CancellationToken cancellationToken);

    Task<Requisition?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>The requisition another app sent with that id (docs/adr/0038); null when there's none.</summary>
    Task<Requisition?> FindBySourceAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>Adds the requisition, or writes over the saved one: lines with an id updated, new ones added, the rest deleted.</summary>
    Task<int> SaveAsync(Requisition requisition, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the requisition's row until the transaction ends (FOR UPDATE): a release takes it first, so two releases of
    /// one requisition at once can't both take its remainder.
    /// </summary>
    Task LockAsync(int id, CancellationToken cancellationToken);

    /// <summary>What requisitions partly released before haven't taken yet, of each item, in standard units: Reorder Stock counts it.</summary>
    Task<IReadOnlyDictionary<int, decimal>> CommittedAsync(CancellationToken cancellationToken);
}

/// <summary>The releases: posted at once, never changed after.</summary>
public interface IReleaseRepository
{
    Task<IReadOnlyList<Release>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Release>> OfRequisitionAsync(int requisitionId, CancellationToken cancellationToken);

    Task<int> AddAsync(Release release, CancellationToken cancellationToken);

    /// <summary>Locks release lines' rows until the transaction ends: two returns of one line at once can't both bring back its rest.</summary>
    Task LockLinesAsync(IReadOnlyCollection<int> releaseLineIds, CancellationToken cancellationToken);
}

/// <summary>The returns to stores, each written with its lines.</summary>
public interface IStoresReturnRepository
{
    Task<IReadOnlyList<StoresReturn>> ListAsync(CancellationToken cancellationToken);

    Task<StoresReturn?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>Whether another app has sent a return with that id already (docs/adr/0038).</summary>
    Task<bool> HasSourceAsync(Guid sourceId, CancellationToken cancellationToken);

    Task<int> SaveAsync(StoresReturn storesReturn, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>What posted returns have brought back of each release line, in standard units.</summary>
    Task<IReadOnlyDictionary<int, decimal>> ReturnedAsync(CancellationToken cancellationToken);
}
