using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>The production plans saved on the Plan screen, and those brought over from TinapayanRMS.</summary>
public interface ISavedPlanRepository
{
    /// <summary>Every saved plan with its lines in order, the newest first.</summary>
    Task<IReadOnlyList<SavedPlan>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves <paramref name="plan"/>: a new one (Id 0) is added; an existing one takes its name, day, half batches and lines,
    /// checked against the Version it was read at, so a save over another PC's change is refused. Checked by
    /// SavedPlanRules first. Returns the plan as saved, with its Id and Version.
    /// </summary>
    Task<SavedPlan> SaveAsync(SavedPlan plan, CancellationToken cancellationToken);

    /// <summary>Deletes the plan, checked against the Version it was read at. One already gone is no error.</summary>
    Task DeleteAsync(int id, uint version, CancellationToken cancellationToken);
}
