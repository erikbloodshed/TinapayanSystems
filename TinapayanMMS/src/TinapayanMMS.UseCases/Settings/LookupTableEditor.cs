using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Settings;

/// <summary>
/// One of Settings' tables (units, categories, locations, departments, taxing schemes): read whole by anyone signed in, the forms picking
/// from it; saved as a table's changes in one transaction by someone with Settings' Edit right. TinapayanRMS's, with the
/// rights and the live change.
/// </summary>
public interface ILookupTableEditor<TItem>
    where TItem : class
{
    Task<IReadOnlyList<TItem>> GetAllAsync(CancellationToken cancellationToken);

    Task SaveAsync(LookupTableChanges<TItem> changes, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ILookupTableEditor{TItem}"/>
internal abstract class LookupTableEditor<TItem>(IUnitOfWork unitOfWork, ICurrentUser current, IChangeFeed feed, ChangeArea area, string noun)
    : ILookupTableEditor<TItem>
    where TItem : class
{
    public async Task<IReadOnlyList<TItem>> GetAllAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        return await ReadAllAsync(cancellationToken);
    }

    public async Task SaveAsync(LookupTableChanges<TItem> changes, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        var normalized = new LookupTableChanges<TItem>([.. changes.Added.Select(Normalize)], [.. changes.Updated.Select(Normalize)], changes.Deleted);
        if (normalized.IsEmpty)
        {
            return;
        }

        await unitOfWork.RunAsync(
            async () =>
            {
                // Read in the transaction, so the names checked against are the ones the writes meet.
                EnsureApart(normalized, await ReadAllAsync(cancellationToken));
                foreach (var id in normalized.Deleted)
                {
                    await EnsureCanDeleteAsync(id, cancellationToken);
                    await DeleteOneAsync(id, cancellationToken);
                }

                foreach (var item in normalized.Updated)
                {
                    await UpdateOneAsync(item, cancellationToken);
                }

                foreach (var item in normalized.Added)
                {
                    await AddOneAsync(item, cancellationToken);
                }

                await EnsureValidAsync(cancellationToken);
                return true;
            },
            cancellationToken);
        feed.Published(area, 0);
    }

    protected abstract Task<IReadOnlyList<TItem>> ReadAllAsync(CancellationToken cancellationToken);

    protected abstract int IdOf(TItem item);

    protected abstract string NameOf(TItem item);

    /// <summary>The item as it's kept: trimmed, checked, refused with why.</summary>
    protected abstract TItem Normalize(TItem item);

    protected abstract Task AddOneAsync(TItem item, CancellationToken cancellationToken);

    protected abstract Task UpdateOneAsync(TItem item, CancellationToken cancellationToken);

    protected abstract Task DeleteOneAsync(int id, CancellationToken cancellationToken);

    protected virtual Task EnsureCanDeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The table as a whole, once the changes are written, before they commit: refused with why, they're undone.</summary>
    protected virtual Task EnsureValidAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    protected virtual void EnsureApart(LookupTableChanges<TItem> changes, IReadOnlyList<TItem> stored) =>
        EnsureApart(changes, stored, NameOf, "named", "a name");

    protected void EnsureApart(LookupTableChanges<TItem> changes, IReadOnlyList<TItem> stored, Func<TItem, string> valueOf, string described, string value)
    {
        var touched = changes.Updated.Select(IdOf).Concat(changes.Deleted).ToHashSet();
        var kept = stored.Where(item => !touched.Contains(IdOf(item))).Select(item => valueOf(item).Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var given in changes.Updated.Concat(changes.Added).Select(item => valueOf(item).Trim()))
        {
            if (!seen.Add(given) || kept.Contains(given))
            {
                throw new BusinessRuleException($"There is already a {noun} {described} '{given}'. Each {noun} needs {value} of its own.");
            }
        }
    }
}
