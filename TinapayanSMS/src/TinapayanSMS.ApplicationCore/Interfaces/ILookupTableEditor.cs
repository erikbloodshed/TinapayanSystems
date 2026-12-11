using TinapayanSMS.ApplicationCore.Rules;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>
/// What one of Settings' tables does to its list (product categories): reads it, checks a Save's changes, and writes every
/// row added, changed or removed at once, as one transaction. A refusal is a <see cref="BusinessRuleException"/>, in
/// words for the shop's staff. As TinapayanRMS's, without its tables kept in an order of their own.
/// </summary>
/// <typeparam name="TItem">The kind of item the list holds.</typeparam>
public interface ILookupTableEditor<TItem>
    where TItem : class
{
    /// <summary>Every item, as stored, by name.</summary>
    Task<IReadOnlyList<TItem>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Refuses changes the list can't take, before anything is asked or written: an item its rules refuse, or two among
    /// them with one name.
    /// </summary>
    void EnsureValid(LookupTableChanges<TItem> changes);

    /// <summary>
    /// Writes <paramref name="changes"/>, checked, as one transaction: all of them or none. A name another item already
    /// has, in any case, is refused.
    /// </summary>
    Task SaveAsync(LookupTableChanges<TItem> changes, CancellationToken cancellationToken);
}

/// <summary>What one of Settings' tables saves at once: the rows added, the rows changed and the rows removed.</summary>
/// <param name="Added">New items, each with id 0.</param>
/// <param name="Updated">Stored items as they're to be, each under its id.</param>
/// <param name="Deleted">The ids of the items removed.</param>
public sealed record LookupTableChanges<TItem>(IReadOnlyList<TItem> Added, IReadOnlyList<TItem> Updated, IReadOnlyList<int> Deleted)
    where TItem : class
{
    /// <summary>Whether there's nothing to save.</summary>
    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Deleted.Count == 0;
}
