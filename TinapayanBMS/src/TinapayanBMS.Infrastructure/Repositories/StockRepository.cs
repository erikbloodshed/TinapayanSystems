using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class StockRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IStockRepository
{
    /// <summary>The advisory lock every post to the stock cards holds for its transaction ("STCK").</summary>
    internal const long StockLock = 0x5354434B;

    /// <summary>The receiving records' series: RR-YYYY-####.</summary>
    internal const string ReceiptSeries = "RR";

    /// <summary>The Stock Adjustment Requests' series: SAR-YYYY-####.</summary>
    internal const string AdjustmentSeries = "SAR";

    private const string GoneText = "That location is no longer there. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<StockLocation>> GetLocationsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        // Pre-weigh first, then primary storage's locations by name (the store is kept as its name, and "PreWeigh" sorts first).
        return await dbContext.StockLocations.AsNoTracking().OrderBy(l => l.Store).ThenBy(l => l.Name).ToListAsync(cancellationToken);
    }

    public async Task<int> SaveLocationAsync(StockLocation location, CancellationToken cancellationToken)
    {
        StockRules.EnsureValidLocation(location);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var storedName = location.Name;
        StockLocation saving;
        if (location.Id == 0)
        {
            saving = new StockLocation { Name = location.Name, Store = StockStore.Primary, IsActive = location.IsActive };
            dbContext.StockLocations.Add(saving);
        }
        else
        {
            saving = await dbContext.StockLocations.SingleOrDefaultAsync(l => l.Id == location.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saving).Property(l => l.Version).OriginalValue = location.Version;
            storedName = saving.Name;
            saving.Name = location.Name;
            saving.IsActive = location.IsActive;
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
            throw new BusinessRuleException($"There's a location called {location.Name} already.", ex);
        }

        return saving.Id;
    }

    public async Task DeleteLocationAsync(int id, CancellationToken cancellationToken)
    {
        if (id == StockLocation.PreWeighId)
        {
            throw new BusinessRuleException("The pre-weigh department is always kept.");
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var location = await dbContext.StockLocations.SingleOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (location is null)
        {
            return;
        }

        if (await dbContext.StockMovements.AnyAsync(m => m.LocationId == id, cancellationToken)
            || await dbContext.StockReceipts.AnyAsync(r => r.LocationId == id, cancellationToken))
        {
            throw new BusinessRuleException($"{location.Name} has stock cards, which keep it. Untick Active instead, and it's no longer offered.");
        }

        dbContext.StockLocations.Remove(location);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StockMaterial>> GetMaterialsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await MaterialsAsync(dbContext, cancellationToken);
    }

    public async Task<IReadOnlyList<StockLot>> GetLotsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await LotsAsync(dbContext, cancellationToken);
    }

    /// <summary>Every lot with grams left (or below none), by material, then earliest expiry, then pre-weigh first.</summary>
    internal static async Task<IReadOnlyList<StockLot>> LotsAsync(TinapayanBMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var locations = await dbContext.StockLocations.AsNoTracking().ToDictionaryAsync(l => l.Id, cancellationToken);
        var balances = await dbContext.StockMovements.AsNoTracking()
            .GroupBy(m => new { m.LocationId, m.RmsMaterialId, m.Lot, m.Expiry })
            .Select(g => new { g.Key.LocationId, g.Key.RmsMaterialId, g.Key.Lot, g.Key.Expiry, Name = g.Max(m => m.MaterialName)!, Grams = g.Sum(m => m.Quantity) })
            .Where(b => b.Grams != 0m)
            .ToListAsync(cancellationToken);
        return
        [
            .. balances
                .Select(b =>
                {
                    var location = locations[b.LocationId];
                    return new StockLot(location.Id, location.Name, location.Store, b.RmsMaterialId, b.Name, b.Lot, b.Expiry, b.Grams);
                })
                .OrderBy(l => l.MaterialName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(l => l.Expiry)
                .ThenBy(l => l.Store)
                .ThenBy(l => l.LocationName, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    public async Task<IReadOnlyList<StockMovement>> GetCardAsync(int materialId, int locationId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockMovements.AsNoTracking()
            .Where(m => m.RmsMaterialId == materialId && m.LocationId == locationId)
            .OrderBy(m => m.At)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<string> ReceiveAsync(StockReceipt receipt, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var location = await dbContext.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == receipt.LocationId, cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        var materials = (await MaterialsAsync(dbContext, cancellationToken)).ToDictionary(m => m.Id);
        foreach (var line in receipt.Lines)
        {
            line.MaterialName = materials.TryGetValue(line.RmsMaterialId, out var material)
                ? material.Name
                : throw new BusinessRuleException("A line's material isn't a purchased ingredient in the recipe copy any more. Sync, then pick it again.");
        }

        StockRules.EnsureValidReceipt(receipt, location);
        await EnsureReceivableAgainstAsync(dbContext, receipt.PurchaseId, cancellationToken);

        var store = location.Store;
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), receipt.ReceivedBy, StockRules.CustodianOf(store), "received it", StockRules.CustodianName(store));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockLock})", cancellationToken);
        var saving = new StockReceipt
        {
            Number = await SavedPlanRepository.TakeNumberAsync(dbContext, ReceiptSeries, receipt.ReceivedAt.Year, cancellationToken),
            ReceivedAt = receipt.ReceivedAt,
            LocationId = location.Id,
            Supplier = receipt.Supplier,
            DeliveryReference = receipt.DeliveryReference,
            ReceivedBy = receipt.ReceivedBy.Trim(),
            Notes = receipt.Notes,
            PurchaseId = receipt.PurchaseId,
            Lines = [.. receipt.Lines.Select((l, i) => new StockReceiptLine
            {
                SortOrder = i, RmsMaterialId = l.RmsMaterialId, MaterialName = l.MaterialName, Quantity = l.Quantity, Lot = l.Lot, Expiry = l.Expiry,
                TemperatureC = l.TemperatureC, IsAccepted = l.IsAccepted, RejectReason = l.RejectReason,
            })],
        };
        dbContext.StockReceipts.Add(saving);
        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.StockMovements.AddRange(saving.Lines.Where(l => l.IsAccepted).Select(l => new StockMovement
        {
            At = saving.ReceivedAt, LocationId = location.Id, RmsMaterialId = l.RmsMaterialId, MaterialName = l.MaterialName, Lot = l.Lot, Expiry = l.Expiry,
            Kind = StockMovementKind.Receipt, Quantity = l.Quantity, Reference = saving.Number, By = saving.ReceivedBy, ReceiptId = saving.Id,
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return saving.Number;
    }

    public async Task<IReadOnlyList<StockReceipt>> GetReceiptsAsync(int count, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var receipts = await dbContext.StockReceipts.AsNoTracking().Include(r => r.Lines)
            .OrderByDescending(r => r.ReceivedAt).ThenByDescending(r => r.Id).Take(count)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        foreach (var receipt in receipts)
        {
            receipt.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        }

        return receipts;
    }

    public async Task RecordLossAsync(StockLoss loss, DateTime at, CancellationToken cancellationToken)
    {
        loss = StockRules.TidyLoss(loss);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var location = await dbContext.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == loss.LocationId, cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        var staff = await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken);
        StaffRules.EnsureSigns(staff, loss.By, StockRules.CustodianOf(location.Store), "posts the loss", StockRules.CustodianName(location.Store));
        StaffRules.EnsureSigns(staff, loss.ConfirmedBy, StaffRoles.QualityAssurance, "initials the loss");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockLock})", cancellationToken);
        var lines = dbContext.StockMovements.Where(m => m.LocationId == location.Id && m.RmsMaterialId == loss.MaterialId && m.Lot == loss.Lot && m.Expiry == loss.Expiry);
        var name = await lines.OrderByDescending(m => m.Id).Select(m => m.MaterialName).FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"{location.Name} has no card for lot {loss.Lot}.");
        StockRules.EnsureCanTake(await lines.SumAsync(m => m.Quantity, cancellationToken), loss.Grams, name, loss.Lot, location.Name);
        dbContext.StockMovements.Add(new StockMovement
        {
            At = at, LocationId = location.Id, RmsMaterialId = loss.MaterialId, MaterialName = name, Lot = loss.Lot, Expiry = loss.Expiry,
            Kind = StockMovementKind.Loss, Quantity = -loss.Grams, Reason = loss.Reason, By = loss.By, ConfirmedBy = loss.ConfirmedBy,
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StockAdjustment>> GetAdjustmentsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StockAdjustments.AsNoTracking().OrderByDescending(a => a.RaisedAt).ThenByDescending(a => a.Id).ToListAsync(cancellationToken);
    }

    public async Task<string> RaiseAdjustmentAsync(StockLot lot, decimal countedGrams, string raisedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var location = await dbContext.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == lot.LocationId, cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), raisedBy, StockRules.CustodianOf(location.Store), "raises it", StockRules.CustodianName(location.Store));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockLock})", cancellationToken);
        var card = await LotBalanceAsync(dbContext, location.Id, lot.MaterialId, lot.Lot, lot.Expiry, cancellationToken);
        StockAdjustmentRules.EnsureCanRaise(card, countedGrams);
        var adjustment = new StockAdjustment
        {
            Number = await SavedPlanRepository.TakeNumberAsync(dbContext, AdjustmentSeries, at.Year, cancellationToken),
            RaisedAt = at, RaisedBy = raisedBy.Trim(), LocationId = location.Id, RmsMaterialId = lot.MaterialId, MaterialName = lot.MaterialName,
            Lot = lot.Lot, Expiry = lot.Expiry, CardGrams = card, CountedGrams = countedGrams,
        };
        dbContext.StockAdjustments.Add(adjustment);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return adjustment.Number;
    }

    public async Task InvestigateAdjustmentAsync(int id, uint version, string cause, string investigatedBy, DateTime at, CancellationToken cancellationToken)
    {
        var tidy = StockAdjustmentRules.TidyCause(cause);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var adjustment = await AdjustmentAsync(dbContext, id, version, cancellationToken);
        StockAdjustmentRules.EnsureAt(adjustment, AdjustmentStep.ToInvestigate);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), investigatedBy, StaffRoles.ProductionPlanner, "investigated it");
        adjustment.Cause = tidy;
        adjustment.InvestigatedBy = investigatedBy.Trim();
        adjustment.InvestigatedAt = at;
        await SaveAdjustmentAsync(dbContext, adjustment, cancellationToken);
    }

    public async Task DecideAdjustmentAsync(int id, uint version, bool approved, string decidedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var adjustment = await AdjustmentAsync(dbContext, id, version, cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), decidedBy, StaffRoles.UpperManagement, "decides it");
        StockAdjustmentRules.EnsureCanDecide(adjustment, decidedBy);
        adjustment.Approved = approved;
        adjustment.DecidedBy = decidedBy.Trim();
        adjustment.DecidedAt = at;
        await SaveAdjustmentAsync(dbContext, adjustment, cancellationToken);
    }

    public async Task PostAdjustmentAsync(int id, uint version, string postedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockLock})", cancellationToken);
        var adjustment = await AdjustmentAsync(dbContext, id, version, cancellationToken);
        StockAdjustmentRules.EnsureAt(adjustment, AdjustmentStep.ToPost);
        var location = await dbContext.StockLocations.AsNoTracking().SingleAsync(l => l.Id == adjustment.LocationId, cancellationToken);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), postedBy, StockRules.CustodianOf(location.Store), "posts it", StockRules.CustodianName(location.Store));
        var difference = StockAdjustmentRules.DifferenceOf(adjustment);
        if (difference < 0m)
        {
            var balance = await LotBalanceAsync(dbContext, location.Id, adjustment.RmsMaterialId, adjustment.Lot, adjustment.Expiry, cancellationToken);
            StockRules.EnsureCanTake(balance, -difference, adjustment.MaterialName, adjustment.Lot, location.Name);
        }

        adjustment.PostedBy = postedBy.Trim();
        adjustment.PostedAt = at;
        dbContext.StockMovements.Add(new StockMovement
        {
            At = at, LocationId = location.Id, RmsMaterialId = adjustment.RmsMaterialId, MaterialName = adjustment.MaterialName, Lot = adjustment.Lot,
            Expiry = adjustment.Expiry, Kind = StockMovementKind.Adjustment, Quantity = difference, Reference = adjustment.Number, Reason = adjustment.Cause,
            By = adjustment.PostedBy, ConfirmedBy = adjustment.DecidedBy,
        });
        await SaveAdjustmentAsync(dbContext, adjustment, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }



    public async Task<IReadOnlyList<UsageLine>> GetUsageToPostAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await UsageAsync(dbContext, null, cancellationToken);
    }

    public async Task PostUsageAsync(int sheetId, string postedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), postedBy, StockRules.CustodianOf(StockStore.PreWeigh), "posts it", StockRules.CustodianName(StockStore.PreWeigh));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({StockLock})", cancellationToken);
        var lines = await UsageAsync(dbContext, sheetId, cancellationToken);
        if (lines.Count == 0)
        {
            throw new BusinessRuleException("That sheet has nothing left to post: its kits' lines are on the cards already.");
        }

        var preWeigh = await dbContext.StockLocations.AsNoTracking().SingleAsync(l => l.Id == StockLocation.PreWeighId, cancellationToken);
        var taken = new Dictionary<(int, string, DateOnly), decimal>();
        foreach (var line in lines)
        {
            if (line.Lot is not { Length: > 0 } lot || line.Expiry is not { } expiry)
            {
                throw new BusinessRuleException($"{line.SheetNumber}'s {line.MaterialName} has no lot and expiry: record them on its kit on Batch Sheets first.");
            }

            var key = (line.MaterialId, lot.ToUpperInvariant(), expiry);
            var before = taken.GetValueOrDefault(key);
            var balance = await LotBalanceAsync(dbContext, preWeigh.Id, line.MaterialId, lot, expiry, cancellationToken) - before;
            StockRules.EnsureCanTake(balance, line.Grams, line.MaterialName, lot, preWeigh.Name);
            taken[key] = before + line.Grams;
            dbContext.StockMovements.Add(new StockMovement
            {
                At = at, LocationId = preWeigh.Id, RmsMaterialId = line.MaterialId, MaterialName = line.MaterialName, Lot = lot, Expiry = expiry,
                Kind = StockMovementKind.Used, Quantity = -line.Grams, Reference = line.SheetNumber, Reason = line.Kit + " kit", By = postedBy.Trim(), PackLineId = line.PackLineId,
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>The recorded kits' lines of purchased ingredients with no card line yet, of one sheet or of all, by sheet.</summary>
    private static async Task<IReadOnlyList<UsageLine>> UsageAsync(TinapayanBMSDbContext dbContext, int? sheetId, CancellationToken cancellationToken)
    {
        var purchased = dbContext.RecipeIngredients.Where(i => i.Source == "Purchased").Select(i => i.Id);
        var posted = dbContext.StockMovements.Where(m => m.PackLineId != null).Select(m => m.PackLineId!.Value);
        var rows = await (
                from line in dbContext.PackLines.AsNoTracking()
                join pack in dbContext.Packs on line.PackId equals pack.Id
                join sheet in dbContext.BatchSheets on pack.BatchSheetId equals sheet.Id
                where pack.WeighedBy != null && sheet.VoidedAt == null && (sheetId == null || sheet.Id == sheetId)
                    && purchased.Contains(line.RmsIngredientId) && !posted.Contains(line.Id)
                select new
                {
                    line.Id, SheetId = sheet.Id, sheet.Number, pack.GroupName, line.RmsIngredientId, line.IngredientName, line.Lot, line.Expiry,
                    Grams = line.ActualGrams ?? line.Grams, line.SortOrder,
                })
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.OrderBy(r => r.Number, StringComparer.Ordinal).ThenBy(r => r.GroupName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.SortOrder)
                .Select(r => new UsageLine(r.Id, r.SheetId, r.Number, r.GroupName, r.RmsIngredientId, r.IngredientName, r.Lot, r.Expiry, r.Grams)),
        ];
    }
    /// <summary>Refuses receiving against a purchase that isn't placed with the supplier (step 8: received against its order).</summary>
    private static async Task EnsureReceivableAgainstAsync(TinapayanBMSDbContext dbContext, int? purchaseId, CancellationToken cancellationToken)
    {
        if (purchaseId is null)
        {
            return;
        }

        var purchase = await dbContext.Purchases.AsNoTracking().SingleOrDefaultAsync(p => p.Id == purchaseId, cancellationToken)
            ?? throw new BusinessRuleException("That purchase is no longer there.");
        if (PurchaseRules.StepOf(purchase) != PurchaseStep.Ordered)
        {
            throw new BusinessRuleException($"{purchase.Number} isn't placed with the supplier yet, so nothing is received against it.");
        }
    }
    /// <summary>A lot's balance at a location: the sum of its card's lines.</summary>
    internal static async Task<decimal> LotBalanceAsync(
        TinapayanBMSDbContext dbContext, int locationId, int materialId, string lot, DateOnly expiry, CancellationToken cancellationToken) =>
        await dbContext.StockMovements
            .Where(m => m.LocationId == locationId && m.RmsMaterialId == materialId && m.Lot == lot && m.Expiry == expiry)
            .SumAsync(m => m.Quantity, cancellationToken);

    private static async Task<StockAdjustment> AdjustmentAsync(TinapayanBMSDbContext dbContext, int id, uint version, CancellationToken cancellationToken)
    {
        var adjustment = await dbContext.StockAdjustments.SingleOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new BusinessRuleException("That Stock Adjustment Request is no longer there.");
        dbContext.Entry(adjustment).Property(a => a.Version).OriginalValue = version;
        return adjustment;
    }

    private static async Task SaveAdjustmentAsync(TinapayanBMSDbContext dbContext, StockAdjustment adjustment, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(adjustment.Number, ex);
        }
    }

    private static async Task<IReadOnlyList<StockMaterial>> MaterialsAsync(TinapayanBMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var ingredients = await dbContext.RecipeIngredients.AsNoTracking().Where(i => i.Source == "Purchased").OrderBy(i => i.Name).ToListAsync(cancellationToken);
        var units = await dbContext.RecipeMaterials.AsNoTracking().ToDictionaryAsync(m => m.Id, m => (m.BuyUnit, m.BaseUnitsPerBuyUnit, m.BuyUnitPrice), cancellationToken);
        return
        [
            .. ingredients.Select(i => units.TryGetValue(i.Id, out var unit)
                ? new StockMaterial(i.Id, i.Name, i.CategoryName, unit.BuyUnit, unit.BaseUnitsPerBuyUnit, unit.BuyUnitPrice)
                : new StockMaterial(i.Id, i.Name, i.CategoryName, null, 1m)),
        ];
    }
}
