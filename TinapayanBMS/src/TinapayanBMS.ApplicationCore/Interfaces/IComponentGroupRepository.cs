using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The component groups (Main, Dry, Wet, …).</summary>
public interface IComponentGroupRepository
{
    /// <summary>Every group, in its order (SortOrder, then name), each with its Version.</summary>
    Task<IReadOnlyList<ComponentGroup>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds (Id 0) or updates a group, after ComponentGroupRules' checks. An update is refused with a SavedSinceException
    /// when the group has been saved since its <see cref="ComponentGroup.Version"/>, the version the form opened. Returns
    /// its id.
    /// </summary>
    Task<int> SaveAsync(ComponentGroup group, CancellationToken cancellationToken);

    /// <summary>
    /// Renames a group, as the Groups list does in place, after ComponentGroupRules' checks: refused with a
    /// SavedSinceException when a form holding it with unsaved changes (its check in <paramref name="checks"/>) opened a
    /// version that's been saved over since.
    /// </summary>
    Task RenameAsync(int id, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken);

    /// <summary>Deletes a group. Refused while any mix weighs part of a batch into it; packs weighed into it keep its name.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
