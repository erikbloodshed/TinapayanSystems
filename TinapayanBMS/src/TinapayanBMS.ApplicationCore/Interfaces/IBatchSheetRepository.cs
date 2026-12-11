using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>A Batch Sheet with what its steps need: its schedule's number, and its kits (the packs weighed against it, with their lines).</summary>
public sealed record SheetWork(BatchSheet Sheet, string ScheduleNumber, IReadOnlyList<Pack> Kits);

/// <summary>A kit line as the Storekeeper records it: what was actually weighed, from which lot.</summary>
public sealed record WeighedLine(int PackLineId, decimal? ActualGrams, string? Lot, DateOnly? Expiry);

/// <summary>
/// A Batch Sheet's steps after it's weighed (SOP-PRD-001, steps 14–17): each kit recorded, QA's check-weigh (C11), the
/// Production Supervisor's release (C12) and the Line Lead's receipt. Each is checked by SheetStepRules, signed by someone
/// holding the step's role (StaffRules), and refused over a step saved since the sheet's <c>version</c> was read.
/// </summary>
public interface IBatchSheetRepository
{
    /// <summary>The sheets of approved schedules, standing or not, newest day first, each with its kits.</summary>
    Task<IReadOnlyList<SheetWork>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>A Storekeeper records a kit: each line's actual weight, lot and expiry, and signs for it.</summary>
    Task RecordAsync(int sheetId, uint version, int packId, string weighedBy, IReadOnlyList<WeighedLine> lines, CancellationToken cancellationToken);

    /// <summary>QA's check-weigh: passed, or failed with what failed.</summary>
    Task CheckAsync(int sheetId, uint version, string checkedBy, bool passed, string? note, DateTime at, CancellationToken cancellationToken);

    /// <summary>The Production Supervisor releases both kits to the line.</summary>
    Task ReleaseAsync(int sheetId, uint version, string releasedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// The Line Lead signs for the kits. Once every standing sheet of the schedule is received, its accepted orders are
    /// released (step 17). Returns the orders released, by number.
    /// </summary>
    Task<IReadOnlyList<string>> ReceiveAsync(int sheetId, uint version, string receivedBy, DateTime at, CancellationToken cancellationToken);
}
