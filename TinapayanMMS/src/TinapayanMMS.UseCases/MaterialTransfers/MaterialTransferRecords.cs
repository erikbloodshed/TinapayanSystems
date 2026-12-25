using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.MaterialTransfers;

/// <summary>
/// A material transfer as its screen lists it (docs/adr/0050): its department by name, its slip, and whether any of its lines
/// waits to be transferred.
/// </summary>
public sealed record MaterialTransferSummary(
    int Id, string Number, MaterialTransferStatus Status, DateOnly TransferredOn, int DepartmentId, string Department, string? SlipNumber,
    bool Waits, DateTime? UpdatedAt);

/// <summary>
/// A transfer's line: its id (0 for a new one), what's typed, and what was last transferred of it (none until it's first
/// transferred). A <paramref name="Removed"/> line was taken off after it was transferred: Transfer puts its stock back.
/// What's settled is the server's: a save takes it from the stored line, never from what's sent.
/// </summary>
public sealed record IssuedLineDetail(
    int Id, int ItemId, int UnitId, decimal Quantity, int LocationId, string Sublocation, DateOnly IssuedOn,
    decimal UomFactor = 0m, decimal StandardQuantity = 0m, bool BringsStock = true, bool Removed = false,
    int? SettledItemId = null, decimal SettledStandardQuantity = 0m, int? SettledLocationId = null, string SettledSublocation = "",
    bool SettledBringsStock = false);

/// <summary>A material transfer as its form edits it.</summary>
public sealed record MaterialTransferDetail(
    int Id, string Number, MaterialTransferStatus Status, DateOnly TransferredOn, int DepartmentId, int LocationId, string? SlipNumber,
    string? ReceivedBy, string? Remarks, int CreatedByUserId, string? CreatedBy, DateTime? UpdatedAt, IReadOnlyList<IssuedLineDetail> Lines);

/// <summary>A transfer's Save or Transfer: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'; <paramref name="SaveKey"/> is a new one's own, the same each time it's sent (docs/adr/0054).</summary>
public sealed record MaterialTransferSaveRequest(MaterialTransferDetail Transfer, DateTime? OpenedSavedAt, Guid? SaveKey = null);

/// <summary>A step on a saved transfer (Reopen, Delete), over the transfer as the form opened it.</summary>
public sealed record MaterialTransferStep(int Id, DateTime? OpenedSavedAt);

/// <summary>What's at a place of an item, for the place a line is taken from.</summary>
public sealed record PlaceStock(int ItemId, int LocationId, string Location, string Sublocation, decimal Quantity);

/// <summary>What a transfer's form picks from: the items, their units, the places and what's at each, and the departments.</summary>
public sealed record MaterialTransferChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<LocationDetail> Locations,
    IReadOnlyList<DepartmentDetail> Departments, IReadOnlyList<PlaceStock> Stock, ReceivingFields Fields, bool AllowsNegativeStock);

/// <summary>A transfer to and from what crosses the wire.</summary>
internal static class MaterialTransferMapping
{
    public static MaterialTransferDetail Detail(MaterialTransfer t, string? createdBy) => new(
        t.Id, t.Number, t.Status, t.TransferredOn, t.DepartmentId, t.LocationId, t.SlipNumber, t.ReceivedBy, t.Remarks, t.CreatedByUserId, createdBy,
        t.UpdatedAt,
        [.. t.Lines.Select(l => new IssuedLineDetail(
            l.Id, l.ItemId, l.UnitId, l.Quantity, l.LocationId, l.Sublocation, l.IssuedOn, l.UomFactor, l.StandardQuantity, l.BringsStock, l.Removed,
            l.SettledItemId, l.SettledStandardQuantity, l.SettledLocationId, l.SettledSublocation, l.SettledBringsStock))]);

    /// <summary>What's typed, the removed lines left out: the server keeps those itself.</summary>
    public static MaterialTransfer Entity(MaterialTransferDetail d) => new()
    {
        Id = d.Id,
        TransferredOn = d.TransferredOn,
        DepartmentId = d.DepartmentId,
        LocationId = d.LocationId,
        SlipNumber = d.SlipNumber,
        ReceivedBy = d.ReceivedBy,
        Remarks = d.Remarks,
        Lines = [.. d.Lines.Where(l => !l.Removed).Select(l => new IssuedLine
        {
            Id = l.Id, ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity, LocationId = l.LocationId, Sublocation = l.Sublocation ?? string.Empty,
            IssuedOn = l.IssuedOn,
        })],
    };
}
