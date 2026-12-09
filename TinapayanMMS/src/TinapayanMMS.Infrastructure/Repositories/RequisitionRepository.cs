using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>The requisitions; a save keeps each line's id, which a release's line refers to.</summary>
public sealed class RequisitionRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IRequisitionRepository
{
    private static readonly RequisitionStatus[] CommittedSteps = [RequisitionStatus.Approved, RequisitionStatus.PartlyReleased];

    public async Task<IReadOnlyList<Requisition>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Requisitions.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.RequestedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<Requisition?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.Requisitions.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<int> SaveAsync(Requisition requisition, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        requisition.UpdatedAt = dbContext.LocalNow();
        if (requisition.Id == 0)
        {
            // A new requisition's lines are new, whatever they were copied from.
            foreach (var line in requisition.Lines)
            {
                line.Id = 0;
            }

            dbContext.Requisitions.Add(requisition);
        }
        else
        {
            var kept = requisition.Lines.Where(l => l.Id != 0).Select(l => l.Id).ToList();
            await dbContext.Set<RequisitionLine>().Where(l => l.RequisitionId == requisition.Id && !kept.Contains(l.Id)).ExecuteDeleteAsync(cancellationToken);
            foreach (var line in requisition.Lines)
            {
                line.RequisitionId = requisition.Id;
            }

            dbContext.Requisitions.Update(requisition);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return requisition.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Requisitions.Where(r => r.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, decimal>> CommittedAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await (
                from line in dbContext.Set<RequisitionLine>()
                join requisition in dbContext.Requisitions on line.RequisitionId equals requisition.Id
                where CommittedSteps.Contains(requisition.Status) && line.ApprovedStandardQuantity > line.ReleasedStandardQuantity
                group line by line.ItemId into byItem
                select new { ItemId = byItem.Key, Quantity = byItem.Sum(l => l.ApprovedStandardQuantity!.Value - l.ReleasedStandardQuantity) })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.ItemId, r => r.Quantity);
    }
}
