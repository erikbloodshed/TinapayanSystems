using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// The products. A save over a version saved since the form opened it is refused, as a customer's is. A product's
/// category is one of the product categories: a save adds one it names that isn't yet, and files the product under the
/// category's name as stored, whatever the case it was typed in.
/// </summary>
public sealed class ProductRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory) : IProductRepository
{
    private const string GoneText = "That product no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Products.AsNoTracking().OrderBy(p => p.Category).ThenBy(p => p.Name).ToListAsync(cancellationToken);
    }

    public async Task<Product?> GetAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<int> SaveAsync(Product product, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(product);
        product.Code = product.Code.Trim();
        product.Name = product.Name.Trim();
        product.Unit = product.Unit.Trim();
        product.Category = Text.Tidy(product.Category);
        product.Notes = Text.Tidy(product.Notes);
        ProductRules.EnsureValid(product);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (product.Category is { } category)
        {
            // Matched in any case by the column's collation; a name already there in another case is left as it is.
            await dbContext.Database.ExecuteSqlAsync(
                $"INSERT INTO product_categories (name) VALUES ({category}) ON CONFLICT DO NOTHING", cancellationToken);
            product.Category = await dbContext.ProductCategories.Where(c => c.Name == category).Select(c => c.Name).SingleAsync(cancellationToken);
        }

        var storedName = product.Name;
        Product saved;
        if (product.Id == 0)
        {
            saved = new Product();
            dbContext.Products.Add(saved);
        }
        else
        {
            saved = await dbContext.Products.SingleOrDefaultAsync(p => p.Id == product.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(p => p.Version).OriginalValue = product.Version;
            storedName = saved.Name;
        }

        saved.Code = product.Code;
        saved.Name = product.Name;
        saved.Category = product.Category;
        saved.Unit = product.Unit;
        saved.Price = product.Price;
        saved.IsVatable = product.IsVatable;
        saved.IsActive = product.IsActive;
        saved.RmsProductId = product.RmsProductId;
        saved.Notes = product.Notes;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(storedName, ex);
        }
        catch (DbUpdateException ex) when (UniqueViolations.IndexOf(ex) is { } index)
        {
            throw new BusinessRuleException(
                index.Contains("code", StringComparison.Ordinal)
                    ? $"Another product has the code {product.Code}. Give this one a code of its own."
                    : $"There is a product named {product.Name} already. Give this one a name of its own.",
                ex);
        }

        await transaction.CommitAsync(cancellationToken);
        return saved.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var product = await dbContext.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return;
        }

        var orders = await dbContext.SalesOrderLines.Where(l => l.ProductId == id).Select(l => l.SalesOrderId).Distinct().CountAsync(cancellationToken);
        if (orders > 0)
        {
            throw new BusinessRuleException(
                $"{product.Name} is on {(orders == 1 ? "an order" : $"{orders} orders")}, so it stays. Clear Active instead, and it is no longer offered for new orders.");
        }

        dbContext.Products.Remove(product);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
