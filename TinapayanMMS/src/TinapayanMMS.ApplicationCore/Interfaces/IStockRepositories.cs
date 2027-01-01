using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>A place stock is kept: a location and a sublocation ('' for none).</summary>
public sealed record StockPlace(int LocationId, string Sublocation);

/// <summary>
/// One movement to post (docs/adr/0022): an item, how much (above 0, standard units), from a place (none: from outside) to a
/// place (none: it left), by which form; a material transfer and a return to storage name the department. Stock is kept by place,
/// with no lots (docs/adr/0049).
/// </summary>
public sealed record StockPosting(
    StockMovementType Type, int ItemId, decimal Quantity, StockPlace? From, StockPlace? To,
    string FormType, int FormId, string FormNumber, int? DepartmentId = null, string? Remarks = null);

/// <summary>
/// The only writer of stock levels and movements (docs/adr/0022), in the saving use case's transaction: it locks the items'
/// rows in id order, refuses a level below 0 naming the item and place (unless the business allows it), and remembers a new
/// sublocation.
/// </summary>
public interface IStockPoster
{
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

/// <summary>An item's stock at a place (docs/adr/0049), as the item's Stock tab and the forms' place pickers list it.</summary>
public sealed record StockAtPlace(int ItemId, int LocationId, string Location, string Sublocation, decimal Quantity)
{
    /// <summary>
    /// Whether anything of it is at the place, either way round. A list gives a place at 0 where the business allows negative
    /// stock (docs/adr/0022), so that a material transfer can take from the place whose receipt isn't typed in yet: something
    /// offered to pick by hand, never something to bring in by the barrowload. Anything that adds a line per place, or
    /// counts the items that have stock, asks this first.
    /// </summary>
    public bool HoldsStock => Quantity != 0m;

    /// <summary>The place as the screens name it: the location, then its sublocation if it has one.</summary>
    public string Place => Sublocation.Length == 0 ? Location : $"{Location}/{Sublocation}";
}

/// <summary>
/// A movement of an item, as its stock card lists it, with the form that made it: a receipt and a return to the supplier
/// name the purchase order itself (docs/adr/0045).
/// </summary>
public sealed record ItemMovement(
    long Id, DateTime OccurredAt, StockMovementType Type, decimal Quantity, string? From, string? To,
    string FormType, int FormId, string FormNumber, string? Department, string UserName, int? PurchaseOrderId = null);

/// <summary>
/// A line naming an item on a purchase order or a material transfer, as the item's Order History lists it: the form
/// (<see cref="FormNumbers.PurchaseOrders"/> or <see cref="FormNumbers.MaterialTransfers"/>), its number (none for a draft
/// order from before forms were numbered on their first save), its day, its supplier or department, its stored step (a
/// purchase order's, or a transfer's), and the line's quantity in its unit, with a purchase order's price, any VAT in it.
/// </summary>
public sealed record ItemOrderRow(
    string FormType, int FormId, int LineId, string? Number, DateOnly On, string? Party,
    PurchaseOrderStatus? OrderStatus, MaterialTransferStatus? TransferStatus, decimal Quantity, string Unit, decimal? UnitPrice);

/// <summary>Stock, and an item's history, as the screens read it.</summary>
public interface IStockReads
{
    /// <summary>The item's stock at each place it has any, in the order of the places' names.</summary>
    Task<IReadOnlyList<StockAtPlace>> StockOfAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>The item's movements, oldest first.</summary>
    Task<IReadOnlyList<ItemMovement>> MovementsOfAsync(int itemId, CancellationToken cancellationToken);

    /// <summary>
    /// The lines naming the item on purchase orders (<paramref name="purchaseOrders"/>) and material transfers
    /// (<paramref name="transfers"/>), each kind only when asked for, oldest first: by day, then purchase orders before
    /// transfers, then the form saved first, then its lines in order. A transfer's line taken off isn't on it.
    /// </summary>
    Task<IReadOnlyList<ItemOrderRow>> OrdersOfAsync(int itemId, bool purchaseOrders, bool transfers, CancellationToken cancellationToken);

    /// <summary>Every item's stock at each place it has any: what the forms' place pickers offer.</summary>
    Task<IReadOnlyList<StockAtPlace>> AllStockAsync(CancellationToken cancellationToken);

    /// <summary>Every item's stock on hand, in standard units.</summary>
    Task<IReadOnlyDictionary<int, decimal>> OnHandAsync(CancellationToken cancellationToken);

    /// <summary>Whether any stock is at the location: it then stays in use (docs/adr/0022).</summary>
    Task<bool> HoldsStockAsync(int locationId, CancellationToken cancellationToken);
}

/// <summary>The purchase orders, each written with its lines, which keep their ids: its received lines refer to them.</summary>
public interface IPurchaseOrderRepository
{
    /// <summary>Every order, the newest first, without its lines: how much they order and how much of it has come.</summary>
    Task<IReadOnlyList<ListedOrder>> ListAsync(CancellationToken cancellationToken);

    /// <summary>A supplier's orders with their lines, the oldest first.</summary>
    Task<IReadOnlyList<PurchaseOrder>> OfSupplierAsync(int supplierId, CancellationToken cancellationToken);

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
    Task<IReadOnlyList<LastOrderedLine>> LastOrderedLinesAsync(CancellationToken cancellationToken);

    /// <summary>The suppliers whose latest order charged a tax had it in its prices already (docs/adr/0051): their next starts so.</summary>
    Task<IReadOnlySet<int>> SuppliersIncludingTaxAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Locks the order's row until the transaction ends (FOR UPDATE): its steps and receiving on it take it first, so two
    /// deliveries typed at once can't both count against what's still to come (docs/adr/0027).
    /// </summary>
    Task LockAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Moves what came against the order to the supplier it's now with (docs/adr/0043): each item's last supplier, while
    /// it's still <paramref name="fromSupplierId"/> and the item's latest received line is the order's. The items whose last
    /// supplier moved.
    /// </summary>
    Task<IReadOnlyList<int>> MoveToSupplierAsync(int id, int fromSupplierId, int toSupplierId, CancellationToken cancellationToken);
}

/// <summary>
/// What came in on the purchase orders and what went back (docs/adr/0045): the orders' own received and returned lines,
/// written whole with the order, in the saving use case's transaction.
/// </summary>
public interface IPurchaseOrderStockRepository
{
    /// <summary>What came in on the order, in the Receive tab's order.</summary>
    Task<IReadOnlyList<ReceivedLine>> ReceivedOfOrderAsync(int purchaseOrderId, CancellationToken cancellationToken);

    /// <summary>Writes the order's received lines whole: those with an id updated, new ones added, the rest deleted.</summary>
    Task SaveReceivedAsync(int purchaseOrderId, IReadOnlyList<ReceivedLine> lines, CancellationToken cancellationToken);

    /// <summary>
    /// The items' last supplier, set as goods come in on an order: each takes the supplier of its latest delivery, so one
    /// typed in behind a delivery that came later doesn't take it (docs/adr/0045).
    /// </summary>
    Task SetLastSupplierAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// Each received line's price, of one of its unit, as its order line was repriced after it came (docs/adr/0043): the
    /// line's other figures, and the stock it moved, left as they are.
    /// </summary>
    Task SetLinePricesAsync(IReadOnlyList<(int LineId, decimal UnitPrice)> prices, CancellationToken cancellationToken);
}

/// <summary>
/// An order as a list has it: without its lines, with what they come to in standard units, <paramref name="Came"/> counting
/// no more of a line than it ordered.
/// </summary>
public sealed record ListedOrder(PurchaseOrder Order, decimal Ordered, decimal Came);

/// <summary>The line an item was last ordered on, and whether its order's prices had a tax, and had it in them already.</summary>
public sealed record LastOrderedLine(PurchaseOrderLine Line, decimal TaxRate, bool PricesIncludeTax)
{
    public VatType VatType => new PurchaseOrder { TaxRate = TaxRate, PricesIncludeTax = PricesIncludeTax }.VatType;
}
