using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class PurchaseRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IPurchaseRepository
{
    /// <summary>The purchases' series: PO-YYYY-####.</summary>
    internal const string Series = "PO";

    private const string GoneText = "That purchase is no longer there.";

    public async Task<IReadOnlyList<PurchaseView>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var purchases = await dbContext.Purchases.AsNoTracking().Include(p => p.Lines)
            .OrderByDescending(p => p.RaisedAt).ThenByDescending(p => p.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var received = (await dbContext.StockReceipts.AsNoTracking()
                .Where(r => r.PurchaseId != null)
                .SelectMany(r => r.Lines.Where(l => l.IsAccepted).Select(l => new { PurchaseId = r.PurchaseId!.Value, l.RmsMaterialId, l.Quantity }))
                .GroupBy(x => new { x.PurchaseId, x.RmsMaterialId })
                .Select(g => new { g.Key.PurchaseId, g.Key.RmsMaterialId, Grams = g.Sum(x => x.Quantity) })
                .ToListAsync(cancellationToken))
            .ToLookup(x => x.PurchaseId);
        return
        [
            .. purchases.Select(p =>
            {
                p.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
                return new PurchaseView(p, received[p.Id].ToDictionary(x => x.RmsMaterialId, x => x.Grams));
            }),
        ];
    }

    public async Task<string> RaiseAsync(Purchase purchase, CancellationToken cancellationToken)
    {
        PurchaseRules.EnsureValid(purchase);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), purchase.RaisedBy, StaffRoles.PurchasingAndWarehouseOfficer, "raised it");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var saving = new Purchase
        {
            Number = await SavedPlanRepository.TakeNumberAsync(dbContext, Series, purchase.RaisedAt.Year, cancellationToken),
            RaisedAt = purchase.RaisedAt, RaisedBy = purchase.RaisedBy.Trim(), Supplier = purchase.Supplier, NeededBy = purchase.NeededBy,
            MaterialRequirementId = purchase.MaterialRequirementId, EstimatedCost = purchase.Lines.Sum(l => l.EstimatedCost ?? 0m),
            Lines = [.. purchase.Lines.Select((l, i) => new PurchaseLine
            {
                SortOrder = i, RmsMaterialId = l.RmsMaterialId, MaterialName = l.MaterialName, Grams = l.Grams, BuyText = l.BuyText, EstimatedCost = l.EstimatedCost,
            })],
        };
        dbContext.Purchases.Add(saving);

        if (purchase.MaterialRequirementId is { } requirementId)
        {
            var materials = purchase.Lines.Select(l => l.RmsMaterialId).ToHashSet();
            var lines = await dbContext.MaterialRequirementLines
                .Where(l => l.MaterialRequirementId == requirementId && materials.Contains(l.RmsMaterialId))
                .ToListAsync(cancellationToken);
            if (lines.FirstOrDefault(l => l.PurchaseNumber is not null) is { } bought)
            {
                throw new BusinessRuleException($"{bought.MaterialName} is on {bought.PurchaseNumber} already. Open the requirement again to see what's left to buy.");
            }

            foreach (var line in lines)
            {
                (line.PurchaseNumber, line.PurchaseNeededBy) = (saving.Number, saving.NeededBy);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return saving.Number;
    }

    public async Task DecideAsync(int id, uint version, bool approved, string? reason, string decidedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var purchase = await PurchaseAsync(dbContext, id, version, cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), decidedBy, StaffRoles.UpperManagement, "decides it");
        PurchaseRules.EnsureCanDecide(purchase, approved, decidedBy, reason);
        purchase.Approved = approved;
        purchase.DecidedBy = decidedBy.Trim();
        purchase.DecidedAt = at;
        purchase.DeclineReason = approved ? null : reason!.Trim();
        await SaveAsync(dbContext, purchase, cancellationToken);
    }

    public async Task<bool> PlaceAsync(int id, uint version, decimal confirmedCost, string orderedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var purchase = await PurchaseAsync(dbContext, id, version, cancellationToken);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), orderedBy, StaffRoles.PurchasingAndWarehouseOfficer, "placed it");
        PurchaseRules.EnsureCanOrder(purchase, confirmedCost);
        var placed = !PurchaseRules.IsAboveApproved(purchase, confirmedCost);
        if (placed)
        {
            (purchase.ConfirmedCost, purchase.OrderedBy, purchase.OrderedAt) = (confirmedCost, orderedBy.Trim(), at);
        }
        else
        {
            // Above what was approved: back to Upper Management at the new price, before anything is committed (step 7).
            (purchase.EstimatedCost, purchase.Approved, purchase.DecidedBy, purchase.DecidedAt) = (confirmedCost, null, null, null);
        }

        await SaveAsync(dbContext, purchase, cancellationToken);
        return placed;
    }

    private static async Task<Purchase> PurchaseAsync(TinapayanBMSDbContext dbContext, int id, uint version, CancellationToken cancellationToken)
    {
        var purchase = await dbContext.Purchases.SingleOrDefaultAsync(p => p.Id == id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        dbContext.Entry(purchase).Property(p => p.Version).OriginalValue = version;
        return purchase;
    }

    private static async Task SaveAsync(TinapayanBMSDbContext dbContext, Purchase purchase, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(purchase.Number, ex);
        }
    }
}
