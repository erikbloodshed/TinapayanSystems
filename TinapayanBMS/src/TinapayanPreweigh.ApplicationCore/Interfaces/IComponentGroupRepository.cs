using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>The component groups (Main, Dry, Wet, …).</summary>
public interface IComponentGroupRepository
{
    /// <summary>Every group, in its order (SortOrder, then name).</summary>
    Task<IReadOnlyList<ComponentGroup>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Adds (Id 0) or updates a group, after ComponentGroupRules' checks. Returns its id.</summary>
    Task<int> SaveAsync(ComponentGroup group, CancellationToken cancellationToken);

    /// <summary>Deletes a group. Refused while any mix weighs part of a batch into it; packs weighed into it keep its name.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
