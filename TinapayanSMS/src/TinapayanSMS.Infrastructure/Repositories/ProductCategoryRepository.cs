using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// The product categories. A product holds its category by name, so the table's Save renames a renamed category's
/// products with it, and leaves a deleted one's uncategorized, in the same transaction. Its deletions, then its changes,
/// then its additions are written one after another, so a name one frees is free for the next.
/// </summary>
public sealed class ProductCategoryRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory) : IProductCategoryRepository
{
    private const string GoneText = "A category in the table is no longer there. It may have been deleted on another PC: press Discard Changes.";

    public async Task<IReadOnlyList<ProductCategory>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var categories = await dbContext.ProductCategories.AsNoTracking().ToListAsync(cancellationToken);
        return [.. categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public void EnsureValid(LookupTableChanges<ProductCategory> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        foreach (var category in changes.Added.Concat(changes.Updated))
        {
            Tidy(category);
            ProductCategoryRules.EnsureValid(category);
        }

        EnsureApart(changes, []);
    }

    public async Task SaveAsync(LookupTableChanges<ProductCategory> changes, CancellationToken cancellationToken)
    {
        EnsureValid(changes);
        if (changes.IsEmpty)
        {
            return;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Read in the transaction, so the names checked against are the ones the writes meet.
        var stored = await dbContext.ProductCategories.ToListAsync(cancellationToken);
        EnsureApart(changes, stored);

        foreach (var category in stored.Where(c => changes.Deleted.Contains(c.Id)))
        {
            await dbContext.Products.Where(p => p.Category == category.Name)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.Category, (string?)null), cancellationToken);
            dbContext.ProductCategories.Remove(category);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var changed in changes.Updated)
        {
            var category = stored.FirstOrDefault(c => c.Id == changed.Id) ?? throw new BusinessRuleException(GoneText);
            if (category.Name != changed.Name)
            {
                var was = category.Name;
                await dbContext.Products.Where(p => p.Category == was)
                    .ExecuteUpdateAsync(set => set.SetProperty(p => p.Category, changed.Name), cancellationToken);
            }

            category.Name = changed.Name;
            category.CodeFormat = changed.CodeFormat;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.ProductCategories.AddRange(changes.Added.Select(c => new ProductCategory { Name = c.Name, CodeFormat = c.CodeFormat }));
        await SaveNamedAsync(dbContext, changes.Added.Count > 0 ? changes.Added[0].Name : string.Empty, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<ProductCategory> AddAsync(ProductCategory category, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(category);
        var added = new ProductCategory { Name = category.Name, CodeFormat = category.CodeFormat };
        Tidy(added);
        ProductCategoryRules.EnsureValid(added);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.ProductCategories.Add(added);
        await SaveNamedAsync(dbContext, added.Name, cancellationToken);
        return added;
    }

    // A name taken by one saved meanwhile, on another PC, is refused as the table refuses one.
    private static async Task SaveNamedAsync(TinapayanSMSDbContext dbContext, string name, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueViolations.IndexOf(ex) is not null)
        {
            throw new BusinessRuleException(TakenText(name), ex);
        }
    }

    private static void Tidy(ProductCategory category)
    {
        category.Name = category.Name.Trim();
        category.CodeFormat = Text.Tidy(category.CodeFormat);
    }

    /// <summary>
    /// Refuses a name given in <paramref name="changes"/> that another category would have too, in any case: another one
    /// changed or added, or one of <paramref name="stored"/> that keeps its name.
    /// </summary>
    private static void EnsureApart(LookupTableChanges<ProductCategory> changes, IReadOnlyList<ProductCategory> stored)
    {
        var touched = changes.Updated.Select(c => c.Id).Concat(changes.Deleted).ToHashSet();
        var kept = stored.Where(c => !touched.Contains(c.Id)).Select(c => c.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var given in changes.Updated.Concat(changes.Added).Select(c => c.Name.Trim()))
        {
            if (!seen.Add(given) || kept.Contains(given))
            {
                throw new BusinessRuleException(TakenText(given));
            }
        }
    }

    private static string TakenText(string name) => $"There's already a category named '{name}'. Each category needs a name of its own.";
}
