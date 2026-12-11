using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>A day of the Daily Check Log: its checks by time, and QA's review once it's given.</summary>
public sealed record DailyCheckDay(DateOnly Day, IReadOnlyList<DailyCheck> Checks, DailyCheckReview? Review);

/// <summary>The Daily Check Log of scale checks and chiller temperatures (SOP-PRD-001, section 6).</summary>
public interface IDailyCheckRepository
{
    Task<DailyCheckDay> GetDayAsync(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Adds a check after DailyCheckRules' checks, signed by any active member of staff; refused once the day is reviewed.</summary>
    Task AddAsync(DailyCheck check, CancellationToken cancellationToken);

    /// <summary>Deletes a check entered by mistake; refused once the day is reviewed.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>QA reviews the day, after which its checks are kept as they are.</summary>
    Task ReviewAsync(DateOnly day, string reviewedBy, DateTime at, CancellationToken cancellationToken);
}
