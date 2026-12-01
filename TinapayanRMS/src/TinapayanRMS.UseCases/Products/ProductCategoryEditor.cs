using FluentValidation;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Products;

/// <summary>
/// What the Products forms' Category picker does, adding a category typed into it, and Settings' Product Categories tab,
/// whose table saves every changed row at once (<see cref="SaveAsync(ProductCategoryChanges, CancellationToken)"/>). A
/// refusal is a <see cref="BusinessRuleException"/>, in words for the shop's staff.
/// </summary>
public interface IProductCategoryEditor
{
    /// <summary>Every category, as stored.</summary>
    Task<IReadOnlyList<ProductCategory>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Refuses a name a category can't take, before anything is written.</summary>
    void EnsureValid(string name);

    /// <summary>Adds a category named <paramref name="name"/>; the category as saved, with its id.</summary>
    Task<ProductCategory> AddAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Refuses changes the categories can't take, before anything is asked or written: a category with no name, or two
    /// among them with one name.
    /// </summary>
    void EnsureValid(ProductCategoryChanges changes);

    /// <summary>
    /// Writes <paramref name="changes"/>, checked, as one transaction: all of them or none. The deleted categories' products
    /// are left uncategorized. A name another category already has, in any case, is refused.
    /// </summary>
    Task SaveAsync(ProductCategoryChanges changes, CancellationToken cancellationToken);
}

/// <summary>What Settings' Product Categories table saves at once: the rows added, the rows changed and the rows removed.</summary>
/// <param name="Added">New categories, each with id 0.</param>
/// <param name="Updated">Stored categories as they're to be, each under its id.</param>
/// <param name="Deleted">The ids of the categories removed.</param>
public sealed record ProductCategoryChanges(IReadOnlyList<ProductCategory> Added, IReadOnlyList<ProductCategory> Updated, IReadOnlyList<int> Deleted)
{
    /// <summary>Whether there's nothing to save.</summary>
    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Deleted.Count == 0;
}

/// <inheritdoc cref="IProductCategoryEditor"/>
public sealed class ProductCategoryEditor(IProductCategoryRepository categoryRepository, IValidator<ProductCategory> validator, IUnitOfWork unitOfWork)
    : IProductCategoryEditor
{
    public void EnsureValid(string name) => Ensure(new ProductCategory { Name = name });

    public Task<IReadOnlyList<ProductCategory>> GetAllAsync(CancellationToken cancellationToken) => categoryRepository.GetAllAsync(cancellationToken);

    public async Task<ProductCategory> AddAsync(string name, CancellationToken cancellationToken)
    {
        var added = new ProductCategory { Name = name };
        Ensure(added);

        // AddAsync fills in the saved id.
        await categoryRepository.AddAsync(added, cancellationToken);
        return added;
    }

    public void EnsureValid(ProductCategoryChanges changes)
    {
        foreach (var category in changes.Added.Concat(changes.Updated))
        {
            Ensure(category);
        }

        EnsureNamesApart(changes, []);
    }

    public async Task SaveAsync(ProductCategoryChanges changes, CancellationToken cancellationToken)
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
            EnsureNamesApart(changes, await categoryRepository.GetAllAsync(cancellationToken));

            // Deletes first, then renames, then additions: a name freed by one is free for the next.
            foreach (var id in changes.Deleted)
            {
                await categoryRepository.DeleteAsync(id, cancellationToken);
            }

            foreach (var category in changes.Updated)
            {
                await categoryRepository.UpdateAsync(category, cancellationToken);
            }

            foreach (var category in changes.Added)
            {
                await categoryRepository.AddAsync(category, cancellationToken);
            }

            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Refuses a name given in <paramref name="changes"/> that another category would have too, in any case: another one
    /// changed or added, or one of <paramref name="stored"/> that keeps its name. Two stored ones already alike don't stop a
    /// save that leaves them be.
    /// </summary>
    private static void EnsureNamesApart(ProductCategoryChanges changes, IReadOnlyList<ProductCategory> stored)
    {
        var touched = changes.Updated.Select(c => c.Id).Concat(changes.Deleted).ToHashSet();
        var kept = stored.Where(c => !touched.Contains(c.Id)).Select(c => c.Name.Trim());
        var given = changes.Updated.Concat(changes.Added).Select(c => c.Name.Trim()).ToList();

        var keptNames = kept.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in given)
        {
            if (!seen.Add(name) || keptNames.Contains(name))
            {
                throw new BusinessRuleException($"There's already a category named '{name}'. Each category needs a name of its own.");
            }
        }
    }

    private void Ensure(ProductCategory category)
    {
        var validation = validator.Validate(category);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }
}
