using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The standing orders, and Generate. A save over a version saved since is refused by PostgreSQL itself, as a group's is;
/// a day a standing order has made an order for already is skipped, and the unique (standing order, date) index stops a
/// second PC's Generate making it twice.
/// </summary>
public sealed class StandingOrderRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IStandingOrderRepository
{
    private const string GoneText = "That standing order no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<StandingOrder>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var all = await dbContext.StandingOrders.AsNoTracking().Include(s => s.Lines).OrderBy(s => s.Name).ToListAsync(cancellationToken);
        foreach (var standing in all)
        {
            standing.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        }

        return all;
    }

    public async Task<int> SaveAsync(StandingOrder standing, CancellationToken cancellationToken)
    {
        StandingOrderRules.EnsureValid(standing);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StandingOrder saved;
        var storedName = standing.Name;
        if (standing.Id == 0)
        {
            saved = new StandingOrder();
            dbContext.StandingOrders.Add(saved);
        }
        else
        {
            saved = await dbContext.StandingOrders.Include(s => s.Lines).SingleOrDefaultAsync(s => s.Id == standing.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(s => s.Version).OriginalValue = standing.Version;
            storedName = saved.Name;
            dbContext.StandingOrderLines.RemoveRange(saved.Lines);
            saved.Lines.Clear();
        }

        saved.StoreId = standing.StoreId;
        saved.Name = standing.Name;
        saved.Days = standing.Days;
        saved.StartDate = standing.StartDate;
        saved.EndDate = standing.EndDate;
        saved.Fulfillment = standing.Fulfillment;
        saved.NeededAt = standing.NeededAt;
        saved.IsActive = standing.IsActive;
        saved.Notes = standing.Notes;
        dbContext.Entry(saved).Property(s => s.Name).IsModified = true;
        var sortOrder = 0;
        foreach (var line in standing.Lines)
        {
            saved.Lines.Add(new StandingOrderLine { SortOrder = ++sortOrder, ProductId = line.ProductId, ProductName = line.ProductName, Quantity = line.Quantity });
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(storedName, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new BusinessRuleException($"There is a standing order called {standing.Name} already.", ex);
        }

        return saved.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.StandingOrders.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> GenerateAsync(DateOnly from, DateOnly to, DateTime receivedAt, CancellationToken cancellationToken)
    {
        StandingOrderRules.EnsureValidRange(from, to);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var standings = await dbContext.StandingOrders.AsNoTracking().Include(s => s.Lines)
            .Where(s => s.IsActive && s.Lines.Count > 0)
            .ToListAsync(cancellationToken);
        var made = await dbContext.ProductionOrders.AsNoTracking()
            .Where(o => o.StandingOrderId != null && o.NeededOn >= from && o.NeededOn <= to)
            .Select(o => new { StandingOrderId = o.StandingOrderId!.Value, o.NeededOn })
            .ToListAsync(cancellationToken);
        var count = 0;
        foreach (var standing in standings)
        {
            var already = made.Where(m => m.StandingOrderId == standing.Id).Select(m => m.NeededOn).ToHashSet();
            foreach (var date in StandingOrderRules.DatesToMake(standing, from, to, already))
            {
                var sortOrder = 0;
                dbContext.ProductionOrders.Add(new ProductionOrder
                {
                    Kind = OrderKind.Replenishment,
                    StoreId = standing.StoreId,
                    OrderNumber = StandingOrderRules.OrderNumberFor(standing, date),
                    ReceivedAt = receivedAt,
                    NeededOn = date,
                    NeededAt = standing.NeededAt,
                    Fulfillment = standing.Fulfillment,
                    Status = OrderStatus.Received,
                    StandingOrderId = standing.Id,
                    Notes = standing.Notes,
                    Lines =
                    [
                        .. standing.Lines.OrderBy(l => l.SortOrder).Select(l => new ProductionOrderLine
                        {
                            SortOrder = ++sortOrder, ProductId = l.ProductId, ProductName = l.ProductName, Quantity = l.Quantity,
                        }),
                    ],
                });
                count++;
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new BusinessRuleException(
                "Some of those orders were made on another computer just now, or a store has an order with one of their numbers already. Generate again to make the rest.", ex);
        }

        return count;
    }
}
