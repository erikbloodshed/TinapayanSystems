using Microsoft.EntityFrameworkCore;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>Settings → Sales: one row, or the law's rates while there's none.</summary>
public sealed class SalesSettingsRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory) : ISalesSettingsRepository
{
    public async Task<SalesSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SalesSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == SalesSettings.SingletonId, cancellationToken)
            ?? new SalesSettings();
    }

    public async Task SetAsync(SalesSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SalesSettingsRules.EnsureValid(settings);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await dbContext.SalesSettings.SingleOrDefaultAsync(s => s.Id == SalesSettings.SingletonId, cancellationToken);
        if (existing is null)
        {
            existing = new SalesSettings();
            dbContext.SalesSettings.Add(existing);
        }

        existing.VatPercent = settings.VatPercent;
        existing.ScPwdDiscountPercent = settings.ScPwdDiscountPercent;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
