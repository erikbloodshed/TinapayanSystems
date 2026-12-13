using System.Text.Json.Serialization;

namespace TinapayanBMS.ApplicationCore.Mms;

// What TinapayanBMS and MMS Server say to each other, copied by hand from TinapayanMMS's UseCases/Production/ProductionRecords.cs
// (its docs/adr/0038). Change them together. A material is TinapayanRMS's, by its id; a quantity is in grams, as the recipe copy
// has it, though MMS counts most materials in kilograms: it converts those, and refuses a material kept in any other unit.

/// <summary>Which server answered, and the department this app's key asks for.</summary>
public sealed record MmsStatus(string Name, string Version, string Department)
{
    public const string AppName = "TinapayanMMS";
}

/// <summary>A material's stock in the warehouse in date on the day asked about, and what's promised of it to other requisitions approved already.</summary>
public sealed record MmsStock(int RmsMaterialId, string Name, string Unit, decimal InStock, decimal Promised)
{
    /// <summary>What's there for another requisition.</summary>
    public decimal Available => Math.Max(0m, InStock - Promised);
}

public sealed record MmsLine(int RmsMaterialId, string Name, string Unit, decimal Quantity);

/// <summary>A requisition to file: who asks for it here, by name, and what for.</summary>
public sealed record MmsRequest(DateOnly RequestedOn, DateOnly NeededOn, string RequestedBy, string? Remarks, IReadOnlyList<MmsLine> Lines);

/// <summary>Where a requisition is in MMS.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MmsRequisitionStatus>))]
public enum MmsRequisitionStatus
{
    Draft,

    /// <summary>Waiting for someone in MMS to approve it.</summary>
    Submitted,
    Approved,
    Rejected,
    PartlyReleased,
    Released,
    ClosedShort,
    Cancelled,
}

public sealed record MmsRequisitionLine(int RmsMaterialId, string Name, string Unit, decimal Asked, decimal? Approved, decimal Released);

/// <summary>A lot released against a requisition, with the place it left. No expiry for a material MMS doesn't track it for.</summary>
public sealed record MmsLot(
    int ReleaseLineId, string ReleaseNumber, DateOnly ReleasedOn, int RmsMaterialId, string Name, string LotNumber, DateOnly? ExpiryDate, string Location, decimal Quantity);

/// <summary>A requisition as it stands: where it is, who decided it and why, and what's been released.</summary>
public sealed record MmsRequisition(
    Guid SourceId, string Number, MmsRequisitionStatus Status, string? Reason, string? DecidedBy, DateTime? DecidedAt,
    IReadOnlyList<MmsRequisitionLine> Lines, IReadOnlyList<MmsLot> Released);

public sealed record MmsCancel(string Reason);

/// <summary>What was released against a requisition but wasn't there to count in: a draft return in MMS, for the warehouse to look into.</summary>
public sealed record MmsReturn(Guid RequisitionSourceId, DateOnly ReturnedOn, string ReportedBy, IReadOnlyList<MmsReturnLine> Lines);

public sealed record MmsReturnLine(int ReleaseLineId, decimal Quantity);

/// <summary>What MMS answers with a failure.</summary>
public sealed record MmsError(string Error, string Kind);
