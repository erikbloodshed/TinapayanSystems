using Microsoft.EntityFrameworkCore;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>Settings → Orders: its one row.</summary>
public sealed class OrderSettingsRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IOrderSettingsRepository
{
    public async Task<OrderSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.OrderSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == OrderSettings.SingletonId, cancellationToken)
            ?? new OrderSettings();
    }

    public async Task SetAsync(OrderSettings settings, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await dbContext.OrderSettings.FirstOrDefaultAsync(s => s.Id == OrderSettings.SingletonId, cancellationToken);
        if (existing is null)
        {
            existing = new OrderSettings();
            dbContext.OrderSettings.Add(existing);
        }

        existing.CutOffTime = settings.CutOffTime;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
