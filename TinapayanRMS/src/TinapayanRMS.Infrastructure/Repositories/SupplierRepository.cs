using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class SupplierRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : ISupplierRepository
{
    public Task<IReadOnlyList<Supplier>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<Supplier>($"SELECT {Columns.Of<Supplier>("s")} FROM suppliers s ORDER BY s.name", null, cancellationToken);

    public async Task AddAsync(Supplier supplier, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.Suppliers.Add(supplier);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Supplier supplier, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == supplier.Id, cancellationToken)
            ?? throw new BusinessRuleException($"Supplier {supplier.Id} does not exist.");

        existing.Name = supplier.Name;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await dbContext.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken) is not { } supplier)
        {
            return;
        }

        // Counted rather than left to the foreign keys, whose refusal reads only "in use elsewhere", so the message can say
        // what still names it.
        var prices = await dbContext.RawMaterialBrandPrices.CountAsync(p => p.SupplierId == id, cancellationToken);
        var entries = await dbContext.RawMaterialPriceHistories.CountAsync(h => h.SupplierId == id, cancellationToken);
        var bases = await dbContext.RawMaterials.CountAsync(m => m.PreferredSupplierId == id, cancellationToken);
        if (prices + entries + bases > 0)
        {
            throw new BusinessRuleException(
                $"'{supplier.Name}' is the supplier of {UsesOf(prices, entries, bases)}. Rename it instead, or pick another supplier there first.");
        }

        await dbContext.Suppliers.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // "3 prices, 2 price history entries and 1 Basis": what names a supplier, leaving out what doesn't.
    private static string UsesOf(int prices, int entries, int bases)
    {
        string[] uses =
        [
            .. prices > 0 ? [$"{prices} {(prices == 1 ? "price" : "prices")}"] : Array.Empty<string>(),
            .. entries > 0 ? [$"{entries} price history {(entries == 1 ? "entry" : "entries")}"] : Array.Empty<string>(),
            .. bases > 0 ? [$"{bases} {(bases == 1 ? "material's Basis" : "materials' Basis")}"] : Array.Empty<string>(),
        ];
        return uses.Length == 1 ? uses[0] : $"{string.Join(", ", uses[..^1])} and {uses[^1]}";
    }
}
