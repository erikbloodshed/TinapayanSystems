using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The products' rules. A save over a version saved since the form opened it is refused: an update by PostgreSQL itself,
/// through the opened xmin, and a first rule by the primary key, when another PC made one first.
/// </summary>
public sealed class ProductRuleRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IProductRuleRepository
{
    public async Task<IReadOnlyList<ProductRule>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ProductRules.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(ProductRule rule, uint? openedVersion, CancellationToken cancellationToken)
    {
        ProductRuleRules.EnsureValid(rule);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var saved = await dbContext.ProductRules.SingleOrDefaultAsync(r => r.RmsProductId == rule.RmsProductId, cancellationToken);
        if (saved is null)
        {
            if (openedVersion is not null)
            {
                throw new SavedSinceException(SavedVersionRules.SavedSinceText(rule.CachedName));
            }

            saved = new ProductRule { RmsProductId = rule.RmsProductId };
            dbContext.ProductRules.Add(saved);
        }
        else if (openedVersion is null)
        {
            throw new SavedSinceException(SavedVersionRules.SavedSinceText(rule.CachedName));
        }
        else
        {
            dbContext.Entry(saved).Property(r => r.Version).OriginalValue = openedVersion.Value;
        }

        saved.CachedName = rule.CachedName;
        saved.MinimumNoticeHours = rule.MinimumNoticeHours;
        saved.DailyCapacity = rule.DailyCapacity;
        saved.IsHighRisk = rule.IsHighRisk;
        saved.MaxHoursToCustomer = rule.MaxHoursToCustomer;
        saved.MaxPerDay = rule.MaxPerDay;
        saved.ChillerSpace = rule.ChillerSpace;
        saved.HoldingTemperature = rule.HoldingTemperature;
        saved.TransportNeeds = rule.TransportNeeds;
        saved.StorageInstructions = rule.StorageInstructions;

        // An unchanged form's Save still writes the row, so the version moves on and every save is one the others see.
        dbContext.Entry(saved).Property(r => r.CachedName).IsModified = true;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(rule.CachedName, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw SavedVersionRules.SavedSince(rule.CachedName, ex);
        }
    }
}
