using Microsoft.EntityFrameworkCore;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>Settings → Sales and Dates: one row, or the law's rates and 12/08/2026 dates while there's none.</summary>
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
        var existing = await RowAsync(dbContext, cancellationToken);
        existing.VatPercent = settings.VatPercent;
        existing.ScPwdDiscountPercent = settings.ScPwdDiscountPercent;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetDateStyleAsync(DateStyle style, CancellationToken cancellationToken)
    {
        DateStyles.EnsureValid(style);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await RowAsync(dbContext, cancellationToken);
        existing.DateStyle = style;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    // The one row, tracked; a new one, the law's rates, added while there's none.
    private static async Task<SalesSettings> RowAsync(TinapayanSMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var existing = await dbContext.SalesSettings.SingleOrDefaultAsync(s => s.Id == SalesSettings.SingletonId, cancellationToken);
        if (existing is null)
        {
            existing = new SalesSettings();
            dbContext.SalesSettings.Add(existing);
        }

        return existing;
    }
}
