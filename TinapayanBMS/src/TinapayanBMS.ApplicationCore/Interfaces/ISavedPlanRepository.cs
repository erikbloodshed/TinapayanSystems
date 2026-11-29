using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The production plans saved on the Plan screen, and those brought over from TinapayanRMS.</summary>
public interface ISavedPlanRepository
{
    /// <summary>Every saved plan with its lines in order, the newest first.</summary>
    Task<IReadOnlyList<SavedPlan>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves <paramref name="plan"/>: a new one (Id 0) is added; an existing one takes its name, day, half batches and lines,
    /// checked against the Version it was read at, so a save over another PC's change is refused. Checked by SavedPlanRules,
    /// and a plan with orders by ScheduleRules: its orders accepted and on no other plan, its number (PS-YYYY-####) taken as
    /// it's first saved with them, and nothing it makes changed while it's approved. Returns the plan as saved, with its Id and Version.
    /// </summary>
    Task<SavedPlan> SaveAsync(SavedPlan plan, CancellationToken cancellationToken);

    /// <summary>Deletes the plan, checked against the Version it was read at; an approved schedule is revised first. One already gone is no error.</summary>
    Task DeleteAsync(int id, uint version, CancellationToken cancellationToken);

    /// <summary>
    /// Approves a Production Schedule (SOP-PRD-001, step 10), checked by ScheduleRules.EnsureCanApprove and against the
    /// Version it was read at. Returns it as saved.
    /// </summary>
    Task<SavedPlan> ApproveAsync(int id, uint version, string approvedBy, DateTime approvedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Revises an approved Production Schedule: its revision goes up one and its approval goes, to be given again once
    /// it's changed; its Batch Sheets are voided, keeping their numbers. Checked against the Version it was read at.
    /// Returns it as saved.
    /// </summary>
    Task<SavedPlan> ReviseAsync(int id, uint version, DateTime revisedAt, CancellationToken cancellationToken);

    /// <summary>
    /// The accepted orders needed on <paramref name="day"/> that no plan but <paramref name="planId"/> is made from, with
    /// their lines, by time and number: what a Production Schedule for the day combines (SOP-PRD-001, step 5).
    /// </summary>
    Task<IReadOnlyList<ProductionOrder>> GetOrdersToScheduleAsync(DateOnly day, int planId, CancellationToken cancellationToken);

    /// <summary>The orders the plans are made from, as the lists show them.</summary>
    Task<IReadOnlyList<OrderSummary>> GetScheduledOrdersAsync(CancellationToken cancellationToken);

    /// <summary>A schedule's Batch Sheets, voided ones too, by number.</summary>
    Task<IReadOnlyList<BatchSheet>> GetSheetsAsync(int planId, CancellationToken cancellationToken);

    /// <summary>
    /// The Batch Sheets standing on approved schedules (none voided), by day then number, with whether packs were weighed
    /// against each: what Prepare weighs from.
    /// </summary>
    Task<IReadOnlyList<SheetToWeigh>> GetSheetsToWeighAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Issues <paramref name="drafts"/> for the approved schedule <paramref name="planId"/> (SOP-PRD-001, step 11), each
    /// numbered BS-YYYY-#### in sequence, in one transaction holding the schedule's row. Refused when the schedule isn't
    /// approved, has been saved since <paramref name="planVersion"/>, or has its revision's sheets issued already
    /// (BatchSheetRules.EnsureCanIssue). Returns the sheets as issued.
    /// </summary>
    Task<IReadOnlyList<BatchSheet>> IssueSheetsAsync(
        int planId, uint planVersion, IReadOnlyList<BatchSheet> drafts, DateTime issuedAt, CancellationToken cancellationToken);
}

/// <summary>A standing Batch Sheet Prepare can weigh: its schedule's number, and whether packs were weighed against it already.</summary>
public sealed record SheetToWeigh(BatchSheet Sheet, string ScheduleNumber, bool IsWeighed);
