using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Production;

// What TinapayanBMS and MMS Server say to each other (docs/adr/0038): copied by hand into TinapayanBMS's
// ApplicationCore/Mms/MmsContracts.cs. Change them together. A material is TinapayanRMS's, by its id there, which MMS's item
// carries (docs/adr/0020); a quantity is in TinapayanRMS's grams for an item kept here in kilograms, and in the item's standard unit,
// which has to be TinapayanRMS's, for any other (ProductionUnits).

/// <summary>Which MMS Server this is, and the department the key asks for.</summary>
public sealed record ProductionStatus(string Name, string Version, string Department);

/// <summary>An item's stock on hand, and what's promised of it to requisitions already approved.</summary>
public sealed record ProductionStock(int RmsMaterialId, string Name, string Unit, decimal InStock, decimal Promised);

/// <summary>A material asked for.</summary>
public sealed record ProductionLine(int RmsMaterialId, string Name, string Unit, decimal Quantity);

/// <summary>A requisition to file: who asks for it there, by name, and what for.</summary>
public sealed record ProductionRequest(DateOnly RequestedOn, DateOnly NeededOn, string RequestedBy, string? Remarks, IReadOnlyList<ProductionLine> Lines);

/// <summary>A requisition's line as it stands.</summary>
public sealed record ProductionRequisitionLine(int RmsMaterialId, string Name, string Unit, decimal Asked, decimal? Approved, decimal Released);

/// <summary>
/// What was released against it, with the place it left. Stock has no lots (docs/adr/0049): <paramref name="LotNumber"/> is
/// empty and <paramref name="ExpiryDate"/> null, kept so the app that reads it (TinapayanBMS) still reads it.
/// </summary>
public sealed record ProductionLot(
    int ReleaseLineId, string ReleaseNumber, DateOnly ReleasedOn, int RmsMaterialId, string Name, string LotNumber, DateOnly? ExpiryDate, string Location, decimal Quantity);

/// <summary>A requisition as it stands: where it is, who decided it and why, and what's been released.</summary>
public sealed record ProductionRequisition(
    Guid SourceId, string Number, RequisitionStatus Status, string? Reason, string? DecidedBy, DateTime? DecidedAt,
    IReadOnlyList<ProductionRequisitionLine> Lines, IReadOnlyList<ProductionLot> Released);

/// <summary>Why a requisition isn't wanted any more.</summary>
public sealed record ProductionCancel(string Reason);

/// <summary>What was released against a requisition but didn't arrive: a draft return, for the warehouse to look into and post.</summary>
public sealed record ProductionReturn(Guid RequisitionSourceId, DateOnly ReturnedOn, string ReportedBy, IReadOnlyList<ProductionReturnLine> Lines);

/// <summary>How much of a release's line didn't arrive.</summary>
public sealed record ProductionReturnLine(int ReleaseLineId, decimal Quantity);
