using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.StockReturns;

/// <summary>
/// A return as its screen lists it (docs/adr/0050): which way it goes, the supplier or department by name, its reference,
/// and whether any of its lines waits to be returned.
/// </summary>
public sealed record StockReturnSummary(
    int Id, string Number, ReturnDirection Direction, ReturnStatus Status, DateOnly ReturnedOn, string Party, string? Reference, bool Waits,
    DateTime? UpdatedAt);

/// <summary>
/// A return's line: its id (0 for a new one), the received line (to a supplier) or issued line (to storage) it takes back,
/// how much in the item's standard unit, the place, the day and why; then what was last returned of it. Its item, and
/// whether it moves stock, are the server's to take from what it takes back. A <paramref name="Removed"/> line was taken off
/// after it was returned: Return reverses it.
/// </summary>
public sealed record StockReturnLineDetail(
    int Id, int? ReceivedLineId, int? IssuedLineId, decimal Quantity, int LocationId, string Sublocation, DateOnly ReturnedOn, string? Reason,
    int ItemId = 0, bool BringsStock = true, bool Removed = false, int? SettledItemId = null, decimal SettledStandardQuantity = 0m,
    int? SettledLocationId = null, string SettledSublocation = "", bool SettledBringsStock = false);

/// <summary>A return as its form edits it.</summary>
public sealed record StockReturnDetail(
    int Id, string Number, ReturnDirection Direction, ReturnStatus Status, DateOnly ReturnedOn, int? SupplierId, int? DepartmentId, string? Reference,
    string? Remarks, int CreatedByUserId, string? CreatedBy, DateTime? UpdatedAt, IReadOnlyList<StockReturnLineDetail> Lines);

/// <summary>A return's Save or Return: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'; <paramref name="SaveKey"/> is a new one's own, the same each time it's sent (docs/adr/0054).</summary>
public sealed record StockReturnSaveRequest(StockReturnDetail Return, DateTime? OpenedSavedAt, Guid? SaveKey = null);

/// <summary>A step on a saved return (Reopen, Delete), over the return as the form opened it.</summary>
public sealed record StockReturnStep(int Id, DateTime? OpenedSavedAt);

/// <summary>
/// What a return's line can take back (docs/adr/0050): a received line of the supplier's orders, or an issued line of the
/// department's transfers, with its form's number, item and place, how much it moved, and how much the returns have taken
/// back of it already.
/// </summary>
public sealed record ReturnSourceLine(
    int SourceLineId, int FormId, string FormNumber, int ItemId, int LocationId, string Sublocation, bool BringsStock, decimal Quantity,
    decimal Returned, DateOnly On);

/// <summary>What a return's form picks from.</summary>
public sealed record StockReturnChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<LocationDetail> Locations,
    IReadOnlyList<Choice> Suppliers, IReadOnlyList<DepartmentDetail> Departments, ReceivingFields Fields);

/// <summary>A return to and from what crosses the wire.</summary>
internal static class StockReturnMapping
{
    public static StockReturnDetail Detail(StockReturn r, string? createdBy) => new(
        r.Id, r.Number, r.Direction, r.Status, r.ReturnedOn, r.SupplierId, r.DepartmentId, r.Reference, r.Remarks, r.CreatedByUserId, createdBy, r.UpdatedAt,
        [.. r.Lines.Select(l => new StockReturnLineDetail(
            l.Id, l.ReceivedLineId, l.IssuedLineId, l.StandardQuantity, l.LocationId, l.Sublocation, l.ReturnedOn, l.Reason, l.ItemId, l.BringsStock, l.Removed,
            l.SettledItemId, l.SettledStandardQuantity, l.SettledLocationId, l.SettledSublocation, l.SettledBringsStock))]);

    /// <summary>What's typed, the removed lines left out: the server keeps those itself.</summary>
    public static StockReturn Entity(StockReturnDetail d) => new()
    {
        Id = d.Id,
        Direction = d.Direction,
        ReturnedOn = d.ReturnedOn,
        SupplierId = d.SupplierId,
        DepartmentId = d.DepartmentId,
        Reference = d.Reference,
        Remarks = d.Remarks,
        Lines = [.. d.Lines.Where(l => !l.Removed).Select(l => new StockReturnLine
        {
            Id = l.Id, ReceivedLineId = l.ReceivedLineId, IssuedLineId = l.IssuedLineId, StandardQuantity = l.Quantity, LocationId = l.LocationId,
            Sublocation = l.Sublocation ?? string.Empty, ReturnedOn = l.ReturnedOn, Reason = l.Reason,
        })],
    };
}
