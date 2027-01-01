using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The saved plans, the Production Schedules among them. A save, an approval or a revision over a version saved since the
/// form opened it is refused by PostgreSQL itself, as a group's is. A schedule's number is taken from its series' row,
/// locked for the save's transaction, so two PCs never take the same one and none is skipped.
/// </summary>
public sealed class SavedPlanRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : ISavedPlanRepository
{
    public const string GoneText = "That plan no longer exists. It may have been deleted on another computer.";

    private static readonly OrderStatus[] SchedulableStatuses = [OrderStatus.Accepted, OrderStatus.Released];

    public async Task<IReadOnlyList<SavedPlan>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SavedPlans.AsNoTracking()
            .Include(p => p.Lines.OrderBy(l => l.SortOrder))
            .Include(p => p.Orders)
            .AsSplitQuery()
            .OrderByDescending(p => p.SavedAt)
            .ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<SavedPlan> SaveAsync(SavedPlan plan, CancellationToken cancellationToken)
    {
        SavedPlanRules.EnsureValid(plan.Name, plan.Lines);
        if (plan.Orders.Count > 0)
        {
            ScheduleRules.EnsureValid(plan);
        }

        List<SavedPlanLine> lines =
        [
            .. plan.Lines.Select((l, i) => new SavedPlanLine
            {
                SortOrder = i,
                ProductId = l.ProductId,
                ProductName = l.ProductName.Length <= Pack.NameMaxLength ? l.ProductName : l.ProductName[..Pack.NameMaxLength],
                Units = l.Units,
                MadeUnits = l.MadeUnits,
                LeftoverUnits = l.LeftoverUnits,
                Shift = Trimmed(l.Shift),
                LineOrOven = Trimmed(l.LineOrOven),
            }),
        ];
        var orderIds = plan.Orders.Select(o => o.ProductionOrderId).Distinct().ToList();

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        SavedPlan saved;
        // A refusal names the plan as it's saved now, as a record view's does: another PC may have renamed it.
        var storedName = plan.Name.Trim();
        if (plan.Id == 0)
        {
            saved = new SavedPlan();
            dbContext.SavedPlans.Add(saved);
        }
        else
        {
            saved = await dbContext.SavedPlans.Include(p => p.Lines).Include(p => p.Orders).AsSplitQuery().SingleOrDefaultAsync(p => p.Id == plan.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);

            // The copy the user opened is the one the save is checked against, and the plan's row is always written (its
            // SavedAt at least), so the check happens even when only its lines changed.
            dbContext.Entry(saved).Property(p => p.Version).OriginalValue = plan.Version;
            storedName = saved.Name;
            dbContext.Entry(saved).Property(p => p.SavedAt).IsModified = true;
            if (saved.ApprovedAt is not null && ScheduleRules.ChangesWhatsMade(saved, new SavedPlan
            {
                MakeOn = plan.MakeOn, HalfBatches = plan.HalfBatches, Lines = lines,
                Orders = [.. orderIds.Select(id => new SavedPlanOrder { ProductionOrderId = id })],
            }))
            {
                throw new BusinessRuleException(
                    $"{saved.ScheduleNumber} is approved, so what it makes cannot change. Revise it first: it then needs approving again.");
            }

            dbContext.SavedPlanLines.RemoveRange(saved.Lines);
            saved.Lines.Clear();
            dbContext.SavedPlanOrders.RemoveRange(saved.Orders);
            saved.Orders.Clear();
        }

        await EnsureSchedulableAsync(dbContext, orderIds, plan.Id, cancellationToken);
        saved.Name = plan.Name.Trim();
        saved.SavedAt = plan.SavedAt;
        saved.MakeOn = plan.MakeOn;
        saved.HalfBatches = plan.HalfBatches;
        saved.PreparedBy = Trimmed(plan.PreparedBy);
        saved.Lines.AddRange(lines);
        saved.Orders.AddRange(orderIds.Select(id => new SavedPlanOrder { ProductionOrderId = id }));
        if (saved.ScheduleNumber is null && orderIds.Count > 0)
        {
            saved.ScheduleNumber = await TakeNumberAsync(dbContext, ScheduleRules.ScheduleSeries, plan.SavedAt.Year, cancellationToken);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(storedName, ex);
        }

        await transaction.CommitAsync(cancellationToken);
        return saved;
    }

    public async Task<SavedPlan> ApproveAsync(int id, uint version, string approvedBy, DateTime approvedAt, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var saved = await LoadAsync(dbContext, id, version, cancellationToken);
        ScheduleRules.EnsureCanApprove(saved, approvedBy);
        var staff = await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken);
        StaffRules.EnsureSigns(staff, saved.PreparedBy, StaffRoles.ProductionPlanner, "prepared the schedule");
        StaffRules.EnsureSigns(staff, approvedBy, StaffRoles.ProductionSupervisor, "approves the schedule");
        saved.ApprovedBy = approvedBy.Trim();
        saved.ApprovedAt = approvedAt;
        await SaveOrRefuseAsync(dbContext, saved, cancellationToken);
        return saved;
    }

    public async Task<SavedPlan> ReviseAsync(int id, uint version, DateTime revisedAt, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var saved = await LoadAsync(dbContext, id, version, cancellationToken);
        ScheduleRules.EnsureCanRevise(saved);
        saved.Revision++;
        saved.ApprovedBy = null;
        saved.ApprovedAt = null;
        await SaveOrRefuseAsync(dbContext, saved, cancellationToken);

        // Once the revision is saved: its sheets no longer stand, though they keep their numbers (section 5).
        await dbContext.BatchSheets.Where(s => s.SavedPlanId == id && s.VoidedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.VoidedAt, revisedAt), cancellationToken);
        return saved;
    }

    public async Task DeleteAsync(int id, uint version, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var saved = await dbContext.SavedPlans.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (saved is null)
        {
            return;
        }

        if (saved.ApprovedAt is not null)
        {
            throw new BusinessRuleException($"{saved.ScheduleNumber} is approved: revise it before it is deleted.");
        }

        if (await dbContext.BatchSheets.AnyAsync(s => s.SavedPlanId == id, cancellationToken))
        {
            throw new BusinessRuleException($"{saved.ScheduleNumber} has had Batch Sheets issued, which keep it in the records.");
        }

        if (await dbContext.MaterialRequirements.AnyAsync(r => r.SavedPlanId == id, cancellationToken))
        {
            throw new BusinessRuleException($"{saved.ScheduleNumber} has a Material Requirement, which keeps it in the records.");
        }

        if (await dbContext.MaterialRequisitions.AnyAsync(r => r.SavedPlanId == id, cancellationToken))
        {
            throw new BusinessRuleException($"{saved.ScheduleNumber} has a Material Requisition, which keeps it in the records.");
        }

        dbContext.Entry(saved).Property(p => p.Version).OriginalValue = version;
        dbContext.SavedPlans.Remove(saved);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(saved.Name, ex);
        }
    }

    public async Task<IReadOnlyList<ProductionOrder>> GetOrdersToScheduleAsync(DateOnly day, int planId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await ProductionOrderRepository.ForScheduleAsync(dbContext, day, planId, cancellationToken);
    }

    public async Task<IReadOnlyList<OrderSummary>> GetScheduledOrdersAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await ProductionOrderRepository.SummariesAsync(
            dbContext.ProductionOrders.Where(o => dbContext.SavedPlanOrders.Any(p => p.ProductionOrderId == o.Id)), cancellationToken);
    }

    public async Task<IReadOnlyList<BatchSheet>> GetSheetsAsync(int planId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.BatchSheets.AsNoTracking().Where(s => s.SavedPlanId == planId).OrderBy(s => s.Number).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SheetToWeigh>> GetSheetsToWeighAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var sheets = await dbContext.BatchSheets.AsNoTracking()
            .Where(s => s.VoidedAt == null)
            .Join(dbContext.SavedPlans.Where(p => p.ApprovedAt != null), s => s.SavedPlanId, p => p.Id, (s, p) => new { Sheet = s, Number = p.ScheduleNumber! })
            .Select(x => new { x.Sheet, x.Number, Weighed = dbContext.Packs.Any(p => p.BatchSheetId == x.Sheet.Id) })
            .OrderBy(x => x.Sheet.MakeOn).ThenBy(x => x.Sheet.Number)
            .ToListAsync(cancellationToken);
        return [.. sheets.Select(x => new SheetToWeigh(x.Sheet, x.Number, x.Weighed))];
    }

    public async Task<IReadOnlyList<BatchSheet>> IssueSheetsAsync(
        int planId, uint planVersion, IReadOnlyList<BatchSheet> drafts, DateTime issuedAt, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // The schedule's row held until the sheets are in, so two PCs can't issue its revision's sheets twice.
        var plan = await dbContext.SavedPlans.FromSql($"SELECT *, xmin FROM saved_plans WHERE id = {planId} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        if (plan.Version != planVersion)
        {
            throw new SavedSinceException(SavedVersionRules.SavedSinceText(plan.ScheduleNumber ?? plan.Name));
        }

        var issuedAlready = await dbContext.BatchSheets.AnyAsync(
            s => s.SavedPlanId == planId && s.ScheduleRevision == plan.Revision && s.VoidedAt == null, cancellationToken);
        BatchSheetRules.EnsureCanIssue(plan, drafts, issuedAlready);
        List<BatchSheet> issued = [];
        foreach (var draft in drafts)
        {
            issued.Add(new BatchSheet
            {
                Number = await TakeNumberAsync(dbContext, ScheduleRules.BatchSheetSeries, issuedAt.Year, cancellationToken),
                SavedPlanId = planId,
                ScheduleRevision = plan.Revision,
                RmsSubAssemblyId = draft.RmsSubAssemblyId,
                RmsIngredientId = draft.RmsIngredientId,
                MixName = Cut(draft.MixName, Pack.NameMaxLength),
                BatchNumber = draft.BatchNumber,
                BatchCount = draft.BatchCount,
                ForText = Cut(draft.ForText, BatchSheet.TextMaxLength),
                OrdersServed = Cut(draft.OrdersServed, BatchSheet.TextMaxLength),
                Allergens = Cut(draft.Allergens, BatchSheet.TextMaxLength),
                RecipeVersion = Cut(draft.RecipeVersion, BatchSheet.TextMaxLength),
                MakeOn = plan.MakeOn,
                IssuedAt = issuedAt,
            });
        }

        dbContext.BatchSheets.AddRange(issued);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return issued;
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    /// <summary>Refuses orders that aren't accepted, or that another plan is made from already.</summary>
    private static async Task EnsureSchedulableAsync(TinapayanBMSDbContext dbContext, List<int> orderIds, int planId, CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
        {
            return;
        }

        var orders = await dbContext.ProductionOrders.AsNoTracking()
            .Where(o => orderIds.Contains(o.Id))
            .Select(o => new { o.Id, o.OrderNumber, o.Status })
            .ToListAsync(cancellationToken);
        if (orders.Count < orderIds.Count)
        {
            throw new BusinessRuleException("One of the plan's orders is no longer in the register. Load the day's orders again.");
        }

        if (orders.FirstOrDefault(o => !SchedulableStatuses.Contains(o.Status)) is { } unaccepted)
        {
            throw new BusinessRuleException($"Order {unaccepted.OrderNumber} is not accepted, so nothing is planned for it. Load the day's orders again.");
        }

        var elsewhere = await dbContext.SavedPlanOrders.AsNoTracking()
            .Where(o => orderIds.Contains(o.ProductionOrderId) && o.SavedPlanId != planId)
            .Join(dbContext.SavedPlans, o => o.SavedPlanId, p => p.Id, (o, p) => new { o.ProductionOrderId, p.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (elsewhere is not null)
        {
            var number = orders.Single(o => o.Id == elsewhere.ProductionOrderId).OrderNumber;
            throw new BusinessRuleException($"Order {number} is on the plan {elsewhere.Name} already, so it is not made twice.");
        }
    }

    /// <summary>The next number of <paramref name="series"/> for <paramref name="year"/>, its row locked until the transaction ends.</summary>
    internal static async Task<string> TakeNumberAsync(TinapayanBMSDbContext dbContext, string series, int year, CancellationToken cancellationToken)
    {
        // A year's first number makes its row; a second PC making it at the same moment waits on the key, then finds it.
        await dbContext.Database.ExecuteSqlAsync(
            $"INSERT INTO form_series (series, year, next) VALUES ({series}, {year}, 1) ON CONFLICT DO NOTHING",
            cancellationToken);
        var row = await dbContext.FormSeries
            .FromSql($"SELECT * FROM form_series WHERE series = {series} AND year = {year} FOR UPDATE")
            .SingleAsync(cancellationToken);
        var number = row.Next;
        row.Next++;
        return ScheduleRules.FormNumber(series, year, number);
    }

    private static async Task<SavedPlan> LoadAsync(TinapayanBMSDbContext dbContext, int id, uint version, CancellationToken cancellationToken)
    {
        var saved = await dbContext.SavedPlans.Include(p => p.Lines).Include(p => p.Orders).AsSplitQuery().SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        dbContext.Entry(saved).Property(p => p.Version).OriginalValue = version;
        return saved;
    }

    private static async Task SaveOrRefuseAsync(TinapayanBMSDbContext dbContext, SavedPlan saved, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(saved.ScheduleNumber ?? saved.Name, ex);
        }
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
