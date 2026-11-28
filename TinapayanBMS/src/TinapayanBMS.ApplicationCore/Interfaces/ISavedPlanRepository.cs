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
    /// it's changed. Checked against the Version it was read at. Returns it as saved.
    /// </summary>
    Task<SavedPlan> ReviseAsync(int id, uint version, CancellationToken cancellationToken);
}
