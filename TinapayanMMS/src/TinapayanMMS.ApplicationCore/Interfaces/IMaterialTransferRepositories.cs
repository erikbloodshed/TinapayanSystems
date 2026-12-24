using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>
/// The material transfers (docs/adr/0050). A save writes what it's given, its lines' settled values among it, and deletes
/// the lines it no longer has; the use case keeps a settled line that was taken off, <see cref="ISettledLine.Removed"/>.
/// </summary>
public interface IMaterialTransferRepository
{
    /// <summary>
    /// Every transfer, newest first, a draft with its lines, in no order. A transferred one is without: they've moved, and
    /// nothing changes them until it's reopened (docs/adr/0050), which makes it a draft.
    /// </summary>
    Task<IReadOnlyList<MaterialTransfer>> ListAsync(CancellationToken cancellationToken);

    /// <summary>One transfer with its lines in their order; null when it's gone.</summary>
    Task<MaterialTransfer?> FindAsync(int id, CancellationToken cancellationToken);

    Task<int> SaveAsync(MaterialTransfer transfer, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Holds the transfer's row until the transaction ends, so two settles of it run one after the other.</summary>
    Task LockAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// A return's lines against a received line, or an issued line: its number, and what of the line it has settled with stock
/// (0 for a draft's that has never been returned).
/// </summary>
public sealed record ReturnedAgainst(int SourceLineId, int StockReturnId, string Number, decimal Quantity);

/// <summary>
/// A line a return can pick (docs/adr/0050): a received line of the supplier's purchase orders, or a transferred line of
/// the department's material transfers, with its form's number, its item and its place, and how much it moved.
/// </summary>
public sealed record ReturnSource(
    int SourceLineId, int FormId, string FormNumber, int ItemId, int LocationId, string Sublocation, bool BringsStock, decimal Quantity, DateOnly On);

/// <summary>The returns, to a supplier and to storage (docs/adr/0050). A save writes what it's given, as a transfer's does.</summary>
public interface IStockReturnRepository
{
    /// <summary>Every return, newest first, a draft with its lines, as the transfers are listed.</summary>
    Task<IReadOnlyList<StockReturn>> ListAsync(CancellationToken cancellationToken);

    Task<StockReturn?> FindAsync(int id, CancellationToken cancellationToken);

    Task<int> SaveAsync(StockReturn stockReturn, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Holds the return's row until the transaction ends.</summary>
    Task LockAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Every return with a line against <paramref name="sourceLineIds"/>, received lines to a supplier or issued lines to
    /// storage, drafts among them, and what each has settled against each line.
    /// </summary>
    Task<IReadOnlyList<ReturnedAgainst>> AgainstAsync(ReturnDirection direction, IReadOnlyCollection<int> sourceLineIds, CancellationToken cancellationToken);

    /// <summary>What a return to the supplier can pick: what came in on its purchase orders.</summary>
    Task<IReadOnlyList<ReturnSource>> ReceivedFromAsync(int supplierId, CancellationToken cancellationToken);

    /// <summary>What a return from the department can pick: what its material transfers took out of stock.</summary>
    Task<IReadOnlyList<ReturnSource>> IssuedToAsync(int departmentId, CancellationToken cancellationToken);

    /// <summary>
    /// The purchase order lines' Return figure counted again from the settled returns to their supplier, for the orders
    /// <paramref name="purchaseOrderIds"/>: Purchase Order Status reads it.
    /// </summary>
    Task RecountReturnedAsync(IReadOnlyCollection<int> purchaseOrderIds, CancellationToken cancellationToken);
}
