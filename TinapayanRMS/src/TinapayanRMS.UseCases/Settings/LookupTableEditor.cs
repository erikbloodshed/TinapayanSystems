using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace TinapayanRMS.UseCases.Settings;

/// <summary>
/// What one of Settings' tables does to its list (product categories): reads it, checks a Save's changes, and writes every
/// row added, changed or removed at once, as one transaction. A refusal is a <see cref="BusinessRuleException"/>, in
/// words for the business's staff.
/// </summary>
/// <typeparam name="TItem">The kind of item the list holds.</typeparam>
public interface ILookupTableEditor<TItem>
    where TItem : class
{
    /// <summary>Every item, as stored.</summary>
    Task<IReadOnlyList<TItem>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Refuses changes the list can't take, before anything is asked or written: an item its validator refuses, or two
    /// among them with one name.
    /// </summary>
    void EnsureValid(LookupTableChanges<TItem> changes);

    /// <summary>
    /// Writes <paramref name="changes"/>, checked, as one transaction: all of them or none. A name another item already
    /// has, in any case, is refused.
    /// </summary>
    Task SaveAsync(LookupTableChanges<TItem> changes, CancellationToken cancellationToken);
}

/// <summary>
/// What one of Settings' tables saves at once: the rows added, the rows changed and the rows removed, and for a table whose
/// order is the items' own (Roles), every row in its order.
/// </summary>
/// <param name="Added">New items, each with id 0.</param>
/// <param name="Updated">Stored items as they're to be, each under its id.</param>
/// <param name="Deleted">The ids of the items removed.</param>
/// <param name="Order">
/// Every item the table keeps, in its order: the added ones the same instances as in <paramref name="Added"/>, whose ids the
/// save fills in before it orders them. Null for a table in name order.
/// </param>
public sealed record LookupTableChanges<TItem>(IReadOnlyList<TItem> Added, IReadOnlyList<TItem> Updated, IReadOnlyList<int> Deleted, IReadOnlyList<TItem>? Order = null)
    where TItem : class
{
    /// <summary>Whether there's nothing to save.</summary>
    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Deleted.Count == 0 && Order is null;
}

/// <summary>
/// The save every Settings table shares (<see cref="ILookupTableEditor{TItem}"/>): each item checked, names kept apart,
/// and the deletions, then the changes, then the additions written in one run of the unit of work, so a name one frees is
/// free for the next, then the order, for a table that keeps one. Each list says how its items are checked, named and
/// written.
/// </summary>
/// <param name="unitOfWork">What makes the writes one transaction.</param>
/// <param name="noun">What an item is called in a refusal: "category".</param>
public abstract class LookupTableEditor<TItem>(IUnitOfWork unitOfWork, string noun) : ILookupTableEditor<TItem>
    where TItem : class
{
    public abstract Task<IReadOnlyList<TItem>> GetAllAsync(CancellationToken cancellationToken);

    public void EnsureValid(LookupTableChanges<TItem> changes)
    {
        foreach (var item in changes.Added.Concat(changes.Updated))
        {
            Ensure(item);
        }

        EnsureApart(changes, []);
    }

    public async Task SaveAsync(LookupTableChanges<TItem> changes, CancellationToken cancellationToken)
    {
        // Async, so a refusal fails the task rather than throwing as it's called.
        EnsureValid(changes);
        if (changes.IsEmpty)
        {
            return;
        }

        await unitOfWork.RunAsync(async () =>
        {
            // Read in the transaction, so the names checked against are the ones the writes meet.
            EnsureApart(changes, await GetAllAsync(cancellationToken));

            foreach (var id in changes.Deleted)
            {
                await DeleteOneAsync(id, cancellationToken);
            }

            await BeforeUpdatesAsync([.. changes.Updated.Select(IdOf)], cancellationToken);
            foreach (var item in changes.Updated)
            {
                await UpdateOneAsync(item, cancellationToken);
            }

            foreach (var item in changes.Added)
            {
                await AddOneAsync(item, cancellationToken);
            }

            if (changes.Order is { } order)
            {
                await ReorderAsync([.. order.Select(IdOf)], cancellationToken);
            }

            return true;
        }, cancellationToken);
    }

    /// <summary>The item's id; 0 for a new one.</summary>
    protected abstract int IdOf(TItem item);

    /// <summary>The item's name, which no two items share in any case.</summary>
    protected abstract string NameOf(TItem item);

    /// <summary>Refuses an item its validator refuses, with why.</summary>
    protected abstract void Ensure(TItem item);

    protected abstract Task AddOneAsync(TItem item, CancellationToken cancellationToken);

    /// <summary>What the items with <paramref name="ids"/> need before they're updated one by one: nothing, for most lists.</summary>
    protected virtual Task BeforeUpdatesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) => Task.CompletedTask;

    protected abstract Task UpdateOneAsync(TItem item, CancellationToken cancellationToken);

    protected abstract Task DeleteOneAsync(int id, CancellationToken cancellationToken);

    /// <summary>Puts the items with <paramref name="ids"/> in that order: nothing, for a list in name order.</summary>
    protected virtual Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Refuses a name given in <paramref name="changes"/> that another item would have too, in any case: another one
    /// changed or added, or one of <paramref name="stored"/> that keeps its name. Two stored ones already alike don't stop a
    /// save that leaves them be.
    /// </summary>
    protected virtual void EnsureApart(LookupTableChanges<TItem> changes, IReadOnlyList<TItem> stored) =>
        EnsureApart(changes, stored, NameOf, "named", "a name");

    /// <summary>
    /// Refuses a value of <paramref name="valueOf"/> given in <paramref name="changes"/> that another item would have too, in
    /// any case, saying it's already <paramref name="described"/> it ("named", "abbreviated") and that each needs
    /// <paramref name="value"/> of its own ("a name", "an abbreviation").
    /// </summary>
    protected void EnsureApart(LookupTableChanges<TItem> changes, IReadOnlyList<TItem> stored, Func<TItem, string> valueOf, string described, string value)
    {
        var touched = changes.Updated.Select(IdOf).Concat(changes.Deleted).ToHashSet();
        var kept = stored.Where(item => !touched.Contains(IdOf(item))).Select(item => valueOf(item).Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var given in changes.Updated.Concat(changes.Added).Select(item => valueOf(item).Trim()))
        {
            if (!seen.Add(given) || kept.Contains(given))
            {
                throw new BusinessRuleException(TakenText(described, value, given));
            }
        }
    }

    /// <summary>
    /// Refuses <paramref name="name"/> when another item than the one with <paramref name="id"/> (0 for a new one) has it,
    /// in any case, as a table's Save does: for an item added or renamed outside the table, from a form's picker or a list's
    /// folders. The database's unique index only refuses the same name in the same case.
    /// </summary>
    protected async Task EnsureNameFreeAsync(string name, int id, CancellationToken cancellationToken)
    {
        var given = name.Trim();
        if ((await GetAllAsync(cancellationToken)).Any(item => IdOf(item) != id && string.Equals(NameOf(item).Trim(), given, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException(TakenText("named", "a name", given));
        }
    }

    private string TakenText(string described, string value, string given) =>
        $"There is already a {noun} {described} '{given}'. Each {noun} needs {value} of its own.";
}
