using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class RequisitionRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IRequisitionRepository
{
    public async Task<IReadOnlyList<MaterialRequisition>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var requisitions = await dbContext.MaterialRequisitions.AsNoTracking().Include(r => r.Lines).Include(r => r.Releases)
            .OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        foreach (var requisition in requisitions)
        {
            Sort(requisition);
        }

        return requisitions;
    }

    public async Task<MaterialRequisition> IssueAsync(int savedPlanId, string? shift, string requestedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var plan = await dbContext.SavedPlans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == savedPlanId, cancellationToken)
            ?? throw new BusinessRuleException("That schedule is no longer there.");
        var requirement = await dbContext.MaterialRequirements.AsNoTracking().Include(r => r.Lines)
            .SingleOrDefaultAsync(r => r.SavedPlanId == plan.Id && r.ScheduleRevision == plan.Revision, cancellationToken);
        RequisitionRules.EnsureCanIssue(plan, requirement);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), requestedBy, StaffRoles.ProductionPlanner, "requested it");
        var tidyShift = RequisitionRules.TidyShift(shift);
        requirement!.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        var preWeigh = await MaterialRequirementRepository.UsableBalancesAsync(
            dbContext, requirement.ProductionDay, [.. requirement.Lines.Select(l => l.RmsMaterialId)], cancellationToken);
        var sheets = await SheetNumbersAsync(dbContext, plan, cancellationToken);

        var requisition = new MaterialRequisition
        {
            SourceId = Guid.NewGuid(),
            SavedPlanId = plan.Id, ScheduleNumber = plan.ScheduleNumber!, ScheduleRevision = plan.Revision, ProductionDay = requirement.ProductionDay, Shift = tidyShift,
            SheetNumbers = RequisitionRules.SheetsText(sheets), RequestedBy = requestedBy.Trim(), RequestedAt = at,
            Lines = [.. RequisitionRules.Lines(requirement, preWeigh)],
        };
        dbContext.MaterialRequisitions.Add(requisition);
        await SaveNewAsync(dbContext, plan, cancellationToken);
        return requisition;
    }

    /// <summary>The schedule's revision's standing Batch Sheets' numbers, in order.</summary>
    private static async Task<IReadOnlyList<string>> SheetNumbersAsync(TinapayanBMSDbContext dbContext, SavedPlan plan, CancellationToken cancellationToken) =>
        await dbContext.BatchSheets.AsNoTracking()
            .Where(s => s.SavedPlanId == plan.Id && s.ScheduleRevision == plan.Revision && s.VoidedAt == null)
            .OrderBy(s => s.Number).Select(s => s.Number)
            .ToListAsync(cancellationToken);

    /// <summary>Saves a new slip, refused when another PC issued the revision's slip just now.</summary>
    private static async Task SaveNewAsync(TinapayanBMSDbContext dbContext, SavedPlan plan, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber} has its requisition for this revision already.", ex);
        }
    }

    public async Task DeleteUnsentAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.MaterialRequisitions.Where(r => r.Id == id && r.WarehouseStatus == null).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task TakeAsync(int id, MmsRequisition said, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var requisition = await dbContext.MaterialRequisitions.Include(r => r.Lines).Include(r => r.Releases).AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (requisition is null)
        {
            return;
        }

        RequisitionRules.Take(requisition, said, at);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException or { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
        {
            // Another PC asked after it this very moment and kept the answer, its lots among it.
        }
    }

    public async Task MarkReturnSentAsync(Guid returnId, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Set<MaterialRequisitionRelease>().Where(r => r.ReturnId == returnId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.ReturnSentAt, at), cancellationToken);
    }

    public async Task CountInAsync(int id, uint version, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), countedBy, StockRules.Custodian, "counted it in", StockRules.CustodianName);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockRepository.StockLock})", cancellationToken);
        var requisition = await RequisitionAsync(dbContext, id, version, cancellationToken);
        EnsureAt(requisition, RequisitionStep.ToCountIn);
        var arrived = RequisitionRules.ToCountIn(requisition);
        RequisitionRules.EnsureCountedIn(arrived, counts);

        // One return for all this count finds short, told to MMS once this is saved (WarehouseRequisitions).
        var (by, returnId) = (countedBy.Trim(), Guid.NewGuid());
        foreach (var release in arrived)
        {
            var counted = counts[release.Id]!.Value;
            (release.CountedInGrams, release.CountedInBy, release.CountedInAt) = (counted, by, at);
            release.ReturnId = counted < release.ReleasedGrams ? returnId : null;
            if (counted > 0m)
            {
                dbContext.StockMovements.Add(new StockMovement
                {
                    At = at, LocationId = StockLocation.PreWeighId, RmsMaterialId = release.RmsMaterialId, MaterialName = release.MaterialName, Lot = release.Lot,
                    Expiry = release.Expiry, Kind = StockMovementKind.TransferIn, Quantity = counted, Reference = requisition.Number, Reason = $"From {release.LocationName}, {release.ReleaseNumber}", By = by,
                });
            }
        }

        // The slip's own row is written too, though only its lots change, so a count-in over another PC's is refused by its version.
        dbContext.Entry(requisition).Property(r => r.RequestedAt).IsModified = true;
        await SaveAsync(dbContext, requisition, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void EnsureAt(MaterialRequisition requisition, RequisitionStep step)
    {
        var at = RequisitionRules.StepOf(requisition);
        if (at != step)
        {
            throw new BusinessRuleException($"{RequisitionRules.NameOf(requisition)} is {RequisitionRules.StepText(at).ToLowerInvariant()}, so that can't be done to it now.");
        }
    }

    private static async Task<MaterialRequisition> RequisitionAsync(TinapayanBMSDbContext dbContext, int id, uint version, CancellationToken cancellationToken)
    {
        var requisition = await dbContext.MaterialRequisitions.Include(r => r.Lines).Include(r => r.Releases).AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new BusinessRuleException("That requisition is no longer there.");
        dbContext.Entry(requisition).Property(r => r.Version).OriginalValue = version;
        Sort(requisition);
        return requisition;
    }

    private static async Task SaveAsync(TinapayanBMSDbContext dbContext, MaterialRequisition requisition, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(RequisitionRules.NameOf(requisition), ex);
        }
    }

    private static void Sort(MaterialRequisition requisition)
    {
        requisition.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        requisition.Releases.Sort((a, b) => a.MmsReleaseLineId.CompareTo(b.MmsReleaseLineId));
    }
}
