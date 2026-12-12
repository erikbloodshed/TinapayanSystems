using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// A Batch Sheet's steps after weighing. Each step writes the sheet's row, its xmin the version the screen read, so a
/// step taken over another PC's since is refused by PostgreSQL itself, as a form's save is.
/// </summary>
public sealed class BatchSheetRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IBatchSheetRepository
{
    private const string GoneText = "That Batch Sheet is no longer there.";

    public async Task<IReadOnlyList<SheetWork>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var sheets = await dbContext.BatchSheets.AsNoTracking()
            .Join(dbContext.SavedPlans.Where(p => p.ScheduleNumber != null), s => s.SavedPlanId, p => p.Id, (s, p) => new { Sheet = s, Number = p.ScheduleNumber! })
            .OrderByDescending(x => x.Sheet.MakeOn).ThenBy(x => x.Sheet.Number)
            .ToListAsync(cancellationToken);
        var ids = sheets.Select(s => s.Sheet.Id).ToList();
        var kits = await dbContext.Packs.AsNoTracking()
            .Include(p => p.Lines.OrderBy(l => l.SortOrder))
            .Include(p => p.Group)
            .Where(p => p.BatchSheetId != null && ids.Contains(p.BatchSheetId.Value))
            .OrderBy(p => p.Group == null ? int.MaxValue : p.Group.SortOrder).ThenBy(p => p.GroupName)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var kitsOf = kits.ToLookup(k => k.BatchSheetId!.Value);
        return [.. sheets.Select(s => new SheetWork(s.Sheet, s.Number, [.. kitsOf[s.Sheet.Id]]))];
    }

    public async Task RecordAsync(int sheetId, uint version, int packId, string weighedBy, IReadOnlyList<WeighedLine> lines, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var sheet = await SheetAsync(dbContext, sheetId, version, cancellationToken);
        var kit = await dbContext.Packs.Include(p => p.Lines).SingleOrDefaultAsync(p => p.Id == packId && p.BatchSheetId == sheetId, cancellationToken)
            ?? throw new BusinessRuleException($"That kit isn't one of {sheet.Number}'s.");
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), weighedBy, StaffRoles.DryStorekeeper | StaffRoles.WetStorekeeper, "weighed the kit", "Storekeeper");
        var lineIds = kit.Lines.Select(l => l.Id).ToList();
        if (await dbContext.StockMovements.AnyAsync(m => m.PackLineId != null && lineIds.Contains(m.PackLineId.Value), cancellationToken))
        {
            throw new BusinessRuleException(
                $"{sheet.Number}'s {kit.GroupName} kit is posted to pre-weigh's stock cards already, so it's kept as it was. A difference is a Stock Adjustment Request.");
        }

        foreach (var weighed in lines)
        {
            if (kit.Lines.FirstOrDefault(l => l.Id == weighed.PackLineId) is { } line)
            {
                line.ActualGrams = weighed.ActualGrams;
                line.Lot = Trimmed(weighed.Lot, Pack.NameMaxLength);
                line.Expiry = weighed.Expiry;
            }
        }

        SheetStepRules.EnsureCanRecord(sheet, kit.Lines);
        kit.WeighedBy = weighedBy.Trim();

        // A kit weighed again after a failed check is checked again.
        if (sheet.CheckPassed == false)
        {
            sheet.CheckPassed = null;
        }

        await SaveAsync(dbContext, sheet, cancellationToken);
    }

    public async Task CheckAsync(int sheetId, uint version, string checkedBy, bool passed, string? note, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var sheet = await SheetAsync(dbContext, sheetId, version, cancellationToken);
        var kits = await dbContext.Packs.AsNoTracking().Include(p => p.Lines).Where(p => p.BatchSheetId == sheetId).ToListAsync(cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), checkedBy, StaffRoles.QualityAssurance, "check-weighs it");
        SheetStepRules.EnsureCanCheck(sheet, kits, checkedBy, passed, note);
        sheet.CheckedBy = checkedBy.Trim();
        sheet.CheckedAt = at;
        sheet.CheckPassed = passed;
        sheet.CheckNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await SaveAsync(dbContext, sheet, cancellationToken);
    }

    public async Task ReleaseAsync(int sheetId, uint version, string releasedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var sheet = await SheetAsync(dbContext, sheetId, version, cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), releasedBy, StaffRoles.ProductionSupervisor, "releases it");
        SheetStepRules.EnsureCanRelease(sheet);
        sheet.ReleasedBy = releasedBy.Trim();
        sheet.ReleasedAt = at;
        await SaveAsync(dbContext, sheet, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ReceiveAsync(int sheetId, uint version, string receivedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var sheet = await SheetAsync(dbContext, sheetId, version, cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), receivedBy, StaffRoles.LineLead, "received it");
        SheetStepRules.EnsureCanReceive(sheet);
        sheet.ReceivedBy = receivedBy.Trim();
        sheet.ReceivedAt = at;
        await SaveAsync(dbContext, sheet, cancellationToken);

        // The schedule's Batch Sheets all back from the line: its orders are released (step 17).
        IReadOnlyList<string> released = [];
        if (!await dbContext.BatchSheets.AnyAsync(s => s.SavedPlanId == sheet.SavedPlanId && s.VoidedAt == null && s.ReceivedAt == null, cancellationToken))
        {
            var orders = await dbContext.ProductionOrders
                .Where(o => o.Status == OrderStatus.Accepted && dbContext.SavedPlanOrders.Any(p => p.SavedPlanId == sheet.SavedPlanId && p.ProductionOrderId == o.Id))
                .ToListAsync(cancellationToken);
            foreach (var order in orders)
            {
                order.Status = OrderStatus.Released;
                order.ClosedAt = at;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            released = [.. orders.Select(o => o.OrderNumber)];
        }

        await transaction.CommitAsync(cancellationToken);
        return released;
    }

    private static async Task<BatchSheet> SheetAsync(TinapayanBMSDbContext dbContext, int sheetId, uint version, CancellationToken cancellationToken)
    {
        var sheet = await dbContext.BatchSheets.SingleOrDefaultAsync(s => s.Id == sheetId, cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        dbContext.Entry(sheet).Property(s => s.Version).OriginalValue = version;
        return sheet;
    }

    /// <summary>Saves the step, the sheet's row always written so its version moves on, or says it was taken over another's.</summary>
    private static async Task SaveAsync(TinapayanBMSDbContext dbContext, BatchSheet sheet, CancellationToken cancellationToken)
    {
        dbContext.Entry(sheet).Property(s => s.Number).IsModified = true;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(sheet.Number, ex);
        }
    }

    private static string? Trimmed(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim().Length <= max ? text.Trim() : text.Trim()[..max];
}
