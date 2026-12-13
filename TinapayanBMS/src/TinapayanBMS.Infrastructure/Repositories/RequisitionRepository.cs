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
    private const string ReleaseLineIndex = "ix_material_requisition_release_mms_release_line_id";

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
        var preWeigh = new Dictionary<int, decimal>(await MaterialRequirementRepository.UsableBalancesAsync(
            dbContext, requirement.ProductionDay, [.. requirement.Lines.Select(l => l.RmsMaterialId)], cancellationToken));
        foreach (var (material, grams) in await OnTheWayAsync(dbContext, requirement.ProductionDay, cancellationToken))
        {
            preWeigh[material] = preWeigh.GetValueOrDefault(material) + grams;
        }

        var sheets = await SheetNumbersAsync(dbContext, plan, cancellationToken);

        var requisition = new MaterialRequisition
        {
            SourceId = Guid.NewGuid(),
            SavedPlanId = plan.Id, ScheduleNumber = plan.ScheduleNumber!, ScheduleRevision = plan.Revision, ProductionDay = requirement.ProductionDay, Shift = tidyShift,
            SheetNumbers = RequisitionRules.SheetsText(sheets), RequestedBy = requestedBy.Trim(), RequestedAt = at,
            Lines = [.. RequisitionRules.Lines(requirement, preWeigh)],
        };
        await SaveNewAsync(dbContext, plan, requisition, cancellationToken);
        return requisition;
    }

    /// <summary>The schedule's revision's standing Batch Sheets' numbers, in order.</summary>
    private static async Task<IReadOnlyList<string>> SheetNumbersAsync(TinapayanBMSDbContext dbContext, SavedPlan plan, CancellationToken cancellationToken) =>
        await dbContext.BatchSheets.AsNoTracking()
            .Where(s => s.SavedPlanId == plan.Id && s.ScheduleRevision == plan.Revision && s.VoidedAt == null)
            .OrderBy(s => s.Number).Select(s => s.Number)
            .ToListAsync(cancellationToken);

    /// <summary>What's released to pre-weigh in date on the day and not counted in yet, by material: asked for already.</summary>
    private static async Task<Dictionary<int, decimal>> OnTheWayAsync(TinapayanBMSDbContext dbContext, DateOnly day, CancellationToken cancellationToken) =>
        await dbContext.Set<MaterialRequisitionRelease>().Where(r => r.CountedInAt == null && r.Expiry >= day)
            .GroupBy(r => r.RmsMaterialId).Select(g => new { g.Key, Grams = g.Sum(r => r.ReleasedGrams) })
            .ToDictionaryAsync(g => g.Key, g => g.Grams, cancellationToken);

    /// <summary>
    /// Saves a new slip in the place of the schedule's last, when that no longer stands for this revision; refused when it does, or
    /// when another PC issued one just now.
    /// </summary>
    private static async Task SaveNewAsync(TinapayanBMSDbContext dbContext, SavedPlan plan, MaterialRequisition requisition, CancellationToken cancellationToken)
    {
        var already = $"{plan.ScheduleNumber} has its requisition for this revision already.";
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var last = await dbContext.MaterialRequisitions.Include(r => r.Lines).Include(r => r.Releases).AsSplitQuery()
            .Where(r => r.SavedPlanId == plan.Id && r.ReplacedBy == null).ToListAsync(cancellationToken);
        if (last.Any(r => r.ScheduleRevision == plan.Revision && RequisitionRules.Stands(r)))
        {
            throw new BusinessRuleException(already);
        }

        try
        {
            last.ForEach(r => r.ReplacedBy = requisition.SourceId);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.MaterialRequisitions.Add(requisition);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException or { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
        {
            throw new BusinessRuleException(already, ex);
        }
    }

    public async Task DeleteUnsentAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var slip = await dbContext.MaterialRequisitions.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.WarehouseStatus == null, cancellationToken);
        if (slip is null || await dbContext.MaterialRequisitions.Where(r => r.Id == id && r.WarehouseStatus == null).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return;
        }

        await dbContext.MaterialRequisitions.Where(r => r.ReplacedBy == slip.SourceId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.ReplacedBy, slip.ReplacedBy), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task MarkGoneAsync(int id, DateTime at, CancellationToken cancellationToken)
    {
        await DeleteUnsentAsync(id, cancellationToken);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.MaterialRequisitions.Where(r => r.Id == id).ExecuteUpdateAsync(
            set => set.SetProperty(r => r.WarehouseStatus, nameof(MmsRequisitionStatus.Cancelled))
                .SetProperty(r => r.WarehouseReason, "TinapayanMMS doesn't have it any more.").SetProperty(r => r.WarehouseReadAt, at),
            cancellationToken);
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
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException or { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ReleaseLineIndex } })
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

    public async Task CountInAsync(int id, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), countedBy, StockRules.Custodian, "counted it in", StockRules.CustodianName);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockRepository.StockLock})", cancellationToken);
        var requisition = await RequisitionAsync(dbContext, id, cancellationToken);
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

        // Only its lots are written, never the slip's own row: MMS's answers, asked for by every PC, change that meanwhile. What another
        // PC has counted in is seen here, under the stock's lock.
        await dbContext.SaveChangesAsync(cancellationToken);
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

    private static async Task<MaterialRequisition> RequisitionAsync(TinapayanBMSDbContext dbContext, int id, CancellationToken cancellationToken)
    {
        var requisition = await dbContext.MaterialRequisitions.Include(r => r.Lines).Include(r => r.Releases).AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new BusinessRuleException("That requisition is no longer there.");
        Sort(requisition);
        return requisition;
    }

    private static void Sort(MaterialRequisition requisition)
    {
        requisition.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        requisition.Releases.Sort((a, b) => a.MmsReleaseLineId.CompareTo(b.MmsReleaseLineId));
    }
}
