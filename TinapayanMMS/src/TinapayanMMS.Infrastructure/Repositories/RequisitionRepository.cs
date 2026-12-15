using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>The requisitions; a save keeps each line's id, which a release's line refers to.</summary>
public sealed class RequisitionRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IRequisitionRepository
{
    // What a requisition still holds back: only the rest of one partly released before releases went in one go (docs/adr/0041).
    private static readonly RequisitionStatus[] CommittedSteps = [RequisitionStatus.PartlyReleased];

    public async Task<IReadOnlyList<Requisition>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return [.. (await dbContext.Requisitions.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.RequestedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken))
            .Select(AsNow)];
    }

    // One from before releases went in one go, at the step it reads as now (RequisitionRules.Now).
    private static Requisition AsNow(Requisition found)
    {
        found.Status = RequisitionRules.Now(found.Status);
        return found;
    }

    public async Task<Requisition?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.Requisitions.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found is null ? null : AsNow(found);
    }

    public async Task<Requisition?> FindBySourceAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.Requisitions.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.SourceId == sourceId, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found is null ? null : AsNow(found);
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

    public async Task LockAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM requisitions WHERE id = {id} FOR UPDATE", cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, decimal>> CommittedAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await (
                from line in dbContext.Set<RequisitionLine>()
                join requisition in dbContext.Requisitions on line.RequisitionId equals requisition.Id
                where CommittedSteps.Contains(requisition.Status) && line.StandardQuantity > line.ReleasedStandardQuantity
                group line by line.ItemId into byItem
                select new { ItemId = byItem.Key, Quantity = byItem.Sum(l => l.StandardQuantity - l.ReleasedStandardQuantity) })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.ItemId, r => r.Quantity);
    }
}

/// <summary>The releases, posted once and never changed.</summary>
public sealed class ReleaseRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IReleaseRepository
{
    public async Task<IReadOnlyList<Release>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Releases.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.ReleasedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Release>> OfRequisitionAsync(int requisitionId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Releases.AsNoTracking().Include(r => r.Lines).Where(r => r.RequisitionId == requisitionId).OrderBy(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<int> AddAsync(Release release, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        dbContext.Releases.Add(release);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return release.Id;
    }

    public async Task LockLinesAsync(IReadOnlyCollection<int> releaseLineIds, CancellationToken cancellationToken)
    {
        int[] ids = [.. releaseLineIds.Distinct().Order()];
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM release_lines WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", cancellationToken);
    }
}

/// <summary>The returns to stores; a save writes a draft's lines anew.</summary>
public sealed class StoresReturnRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStoresReturnRepository
{
    public async Task<IReadOnlyList<StoresReturn>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StoresReturns.AsNoTracking().OrderByDescending(r => r.ReturnedOn).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<StoresReturn?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var found = await dbContext.StoresReturns.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        found?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return found;
    }

    public async Task<bool> HasSourceAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StoresReturns.AnyAsync(r => r.SourceId == sourceId, cancellationToken);
    }

    public async Task<int> SaveAsync(StoresReturn storesReturn, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        storesReturn.UpdatedAt = dbContext.LocalNow();
        var lines = storesReturn.Lines;
        storesReturn.Lines = [];
        if (storesReturn.Id == 0)
        {
            dbContext.StoresReturns.Add(storesReturn);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.StoresReturns.Update(storesReturn);
            await dbContext.Set<StoresReturnLine>().Where(l => l.StoresReturnId == storesReturn.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var line in lines)
        {
            line.Id = 0;
            line.StoresReturnId = storesReturn.Id;
            dbContext.Add(line);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        storesReturn.Lines = lines;
        return storesReturn.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.StoresReturns.Where(r => r.Id == id && r.Status == ReceiptStatus.Draft).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, decimal>> ReturnedAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await (
                from line in dbContext.Set<StoresReturnLine>()
                join storesReturn in dbContext.StoresReturns on line.StoresReturnId equals storesReturn.Id
                where storesReturn.Status == ReceiptStatus.Posted
                group line by line.ReleaseLineId into byLine
                select new { ReleaseLineId = byLine.Key, Quantity = byLine.Sum(l => l.Quantity) })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.ReleaseLineId, r => r.Quantity);
    }
}
