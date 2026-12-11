using Microsoft.EntityFrameworkCore;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// What's been made for each day's orders. A count is written over the version it was read at, so PostgreSQL itself
/// refuses one changed since (its xmin), and two PCs adding the same count at once meet at its unique index: either way
/// the later is refused, never written over the other unseen.
/// </summary>
public sealed class ProductionCountRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, TimeProvider clock) : IProductionCountRepository
{
    public async Task<IReadOnlyList<ProductionCount>> GetBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ProductionCounts.AsNoTracking().Include(c => c.Product)
            .Where(c => c.Day >= from && c.Day <= to)
            .OrderBy(c => c.Day).ThenBy(c => c.ProductId).ThenBy(c => c.Unit)
            .ToListAsync(cancellationToken);
    }

    public async Task<ProductionCount> SetAsync(
        DateOnly day, int productId, string unit, decimal produced, uint? readVersion, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ProductionReports.EnsureProduced(produced);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var count = await dbContext.ProductionCounts.SingleOrDefaultAsync(c => c.Day == day && c.ProductId == productId && c.Unit == unit, cancellationToken);
        if (count is null)
        {
            if (readVersion is not null)
            {
                // Read, then gone: it can't be, as nothing deletes one; but a write over what isn't there is refused all the same.
                throw ProductionReports.CountedSince(name);
            }

            count = new ProductionCount { Day = day, ProductId = productId, Unit = unit };
            dbContext.ProductionCounts.Add(count);
        }
        else if (readVersion is null)
        {
            throw ProductionReports.CountedSince(name);
        }
        else
        {
            dbContext.Entry(count).Property(c => c.Version).OriginalValue = readVersion.Value;
        }

        count.Produced = produced;
        count.ChangedAt = clock.GetLocalNow().DateTime;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw ProductionReports.CountedSince(name, ex);
        }
        catch (DbUpdateException ex) when (UniqueViolations.IndexOf(ex) is not null)
        {
            throw ProductionReports.CountedSince(name, ex);
        }

        return count;
    }
}
