using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class RequisitionRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IRequisitionRepository
{
    /// <summary>The Material Requisition &amp; Transfer slips' series: MRS-YYYY-####.</summary>
    internal const string Series = "MRS";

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
            dbContext, StockStore.PreWeigh, requirement.ProductionDay, [.. requirement.Lines.Select(l => l.RmsMaterialId)], cancellationToken);
        var sheets = await SheetNumbersAsync(dbContext, plan, cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var requisition = new MaterialRequisition
        {
            Number = await SavedPlanRepository.TakeNumberAsync(dbContext, Series, at.Year, cancellationToken),
            SavedPlanId = plan.Id, ScheduleNumber = plan.ScheduleNumber!, ScheduleRevision = plan.Revision, ProductionDay = requirement.ProductionDay, Shift = tidyShift,
            SheetNumbers = RequisitionRules.SheetsText(sheets), RequestedBy = requestedBy.Trim(), RequestedAt = at,
            Lines = [.. RequisitionRules.Lines(requirement, preWeigh)],
        };
        dbContext.MaterialRequisitions.Add(requisition);
        await SaveNewAsync(dbContext, plan, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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

    public async Task ReleaseAsync(int id, uint version, string releasedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), releasedBy, StaffRoles.PurchasingAndWarehouseOfficer, "released it");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockRepository.StockLock})", cancellationToken);
        var requisition = await RequisitionAsync(dbContext, id, version, cancellationToken);
        EnsureAt(requisition, RequisitionStep.ToRelease);

        var primary = (await StockRepository.LotsAsync(dbContext, cancellationToken)).Where(l => l.Store == StockStore.Primary).ToList();
        var picks = RequisitionRules.Picks(requisition, primary);
        requisition.Releases.AddRange(picks);
        dbContext.StockMovements.AddRange(picks.Select(p => new StockMovement
        {
            At = at, LocationId = p.LocationId, RmsMaterialId = p.RmsMaterialId, MaterialName = p.MaterialName, Lot = p.Lot, Expiry = p.Expiry,
            Kind = StockMovementKind.TransferOut, Quantity = -p.ReleasedGrams, Reference = requisition.Number, Reason = "To pre-weigh", By = releasedBy.Trim(),
        }));
        (requisition.ReleasedBy, requisition.ReleasedAt) = (releasedBy.Trim(), at);
        await SaveAsync(dbContext, requisition, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task CountInAsync(int id, uint version, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), countedBy, StockRules.CustodianOf(StockStore.PreWeigh), "counted it in", StockRules.CustodianName(StockStore.PreWeigh));
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockRepository.StockLock})", cancellationToken);
        var requisition = await RequisitionAsync(dbContext, id, version, cancellationToken);
        EnsureAt(requisition, RequisitionStep.ToCountIn);
        RequisitionRules.EnsureCountedIn(requisition, counts);

        var by = countedBy.Trim();
        foreach (var release in requisition.Releases)
        {
            var counted = counts[release.Id]!.Value;
            release.CountedInGrams = counted;
            if (counted > 0m)
            {
                dbContext.StockMovements.Add(Movement(release, StockLocation.PreWeighId, counted, requisition.Number, $"From {release.LocationName}", by, at));
            }

            // What didn't arrive goes back onto the card it left, so both cards show what actually moved (step 13).
            if (release.ReleasedGrams - counted is > 0m and var back)
            {
                dbContext.StockMovements.Add(Movement(release, release.LocationId, back, requisition.Number, "Not counted in at pre-weigh: settled at the count-in", by, at));
            }
        }

        (requisition.CountedInBy, requisition.CountedInAt) = (by, at);
        await SaveAsync(dbContext, requisition, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static StockMovement Movement(MaterialRequisitionRelease release, int locationId, decimal grams, string reference, string reason, string by, DateTime at) => new()
    {
        At = at, LocationId = locationId, RmsMaterialId = release.RmsMaterialId, MaterialName = release.MaterialName, Lot = release.Lot, Expiry = release.Expiry,
        Kind = StockMovementKind.TransferIn, Quantity = grams, Reference = reference, Reason = reason, By = by,
    };

    private static void EnsureAt(MaterialRequisition requisition, RequisitionStep step)
    {
        var at = RequisitionRules.StepOf(requisition);
        if (at != step)
        {
            throw new BusinessRuleException($"{requisition.Number} is {RequisitionRules.StepText(at).ToLowerInvariant()}, so that can't be done to it now.");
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
            throw SavedVersionRules.SavedSince(requisition.Number, ex);
        }
    }

    private static void Sort(MaterialRequisition requisition)
    {
        requisition.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        requisition.Releases.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
    }
}
