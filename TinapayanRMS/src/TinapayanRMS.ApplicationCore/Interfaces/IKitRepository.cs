using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>The kits a batch's lines are weighed out into (<see cref="Kit"/>), Settings → Kits' list, in their order.</summary>
public interface IKitRepository
{
    /// <summary>Every kit, in its order, ties by name.</summary>
    Task<IReadOnlyList<Kit>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Adds the kit after all the others (its SortOrder is set here, one past the last), filling in its id.</summary>
    Task AddAsync(Kit kit, CancellationToken cancellationToken);

    /// <summary>Renames the kit; its place is <see cref="ReorderAsync"/>'s.</summary>
    Task UpdateAsync(Kit kit, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the kit, unless a sub-recipe's line, an add-in or a section line still goes in it, which is refused saying how
    /// many: renaming it, or putting those lines in another kit first, is the way out. The others are numbered again.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Numbers the kits with <paramref name="ids"/> 1, 2, 3… in that order, and any kit not among them after, in the order
    /// it had: Settings' Kits table's order, as its Save writes it.
    /// </summary>
    Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Puts the stored lines <paramref name="targets"/> stand for in the kit <paramref name="kitId"/> (null for the batch's
    /// own), all or none: refused, writing nothing, when the kit's gone, or when a line isn't as it was read (gone, or with
    /// another item or kit: saved since), which is a <see cref="SavedSinceException"/>. Each record the lines are part of is
    /// stamped as saved now, so a form that opened it before refuses to save over the kit (SavedVersionRules). Only the
    /// kits are written: no cost moves and no product version is recorded.
    /// </summary>
    Task PutInKitAsync(IReadOnlyCollection<KitTarget> targets, int? kitId, CancellationToken cancellationToken);
}
