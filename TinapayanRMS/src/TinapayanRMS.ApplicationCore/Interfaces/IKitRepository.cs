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

}
