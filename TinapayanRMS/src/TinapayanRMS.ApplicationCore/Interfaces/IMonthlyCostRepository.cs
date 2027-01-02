using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>What each month cost the business (<see cref="MonthlyCost"/>), typed in Settings → Monthly Costs.</summary>
public interface IMonthlyCostRepository
{
    /// <summary>Every month, the latest first.</summary>
    Task<IReadOnlyList<MonthlyCost>> GetAllAsync(CancellationToken cancellationToken);

    Task AddAsync(MonthlyCost cost, CancellationToken cancellationToken);

    Task UpdateAsync(MonthlyCost cost, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the rows with <paramref name="ids"/> off their months until each is updated, so one can be given a month another
    /// still has: two swapped, or several each moved by one. Only inside the transaction that updates them all.
    /// </summary>
    Task SetAsideAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
