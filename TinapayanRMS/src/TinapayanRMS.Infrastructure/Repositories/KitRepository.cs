using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class KitRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IKitRepository
{
    public Task<IReadOnlyList<Kit>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<Kit>($"SELECT {Columns.Of<Kit>("k")} FROM kits k ORDER BY k.sort_order, k.name", null, cancellationToken);

    public async Task AddAsync(Kit kit, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        kit.SortOrder = (await dbContext.Kits.MaxAsync(k => (int?)k.SortOrder, cancellationToken) ?? 0) + 1;
        dbContext.Kits.Add(kit);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Kit kit, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await dbContext.Kits.FirstOrDefaultAsync(k => k.Id == kit.Id, cancellationToken)
            ?? throw new BusinessRuleException($"Kit {kit.Id} does not exist.");

        existing.Name = kit.Name;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await dbContext.Kits.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, cancellationToken) is not { } kit)
        {
            return;
        }

        // Counted rather than left to the foreign keys, whose refusal reads only "in use elsewhere", so the message can say
        // what still goes in it. Deleted products' lines count too: they come back with the product.
        var lines = await dbContext.SubRecipeLines.CountAsync(l => l.KitId == id, cancellationToken);
        var addIns = await dbContext.UsageAddInLines.CountAsync(l => l.KitId == id, cancellationToken)
            + await dbContext.IngredientAddInLines.CountAsync(l => l.KitId == id, cancellationToken);
        var sectionLines = await dbContext.UsageSectionLines.CountAsync(l => l.KitId == id, cancellationToken);
        if (lines + addIns + sectionLines > 0)
        {
            throw new BusinessRuleException(
                $"'{kit.Name}' is the kit of {UsesOf(lines, addIns, sectionLines)}. Rename it instead, or put those lines in another kit first.");
        }

        await dbContext.Kits.Where(k => k.Id == id).ExecuteDeleteAsync(cancellationToken);
        Renumber(await InOrderAsync(dbContext, cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var kits = await InOrderAsync(dbContext, cancellationToken);

        // The ones named first, in their order (a stable sort keeps the rest as they were).
        var place = ids.Distinct().Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index);
        Renumber([.. kits.OrderBy(k => place.TryGetValue(k.Id, out var index) ? index : int.MaxValue)]);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Every kit in its order, ties by name, as the Kits tab lists them.</summary>
    private static Task<List<Kit>> InOrderAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken) =>
        dbContext.Kits.OrderBy(k => k.SortOrder).ThenBy(k => k.Name).ToListAsync(cancellationToken);

    private static void Renumber(List<Kit> kits)
    {
        for (var i = 0; i < kits.Count; i++)
        {
            kits[i].SortOrder = i + 1;
        }
    }

    // "14 sub-recipe lines, 3 add-ins and 1 section line": what goes in a kit, leaving out what doesn't.
    private static string UsesOf(int lines, int addIns, int sectionLines)
    {
        string[] uses =
        [
            .. lines > 0 ? [$"{lines} sub-recipe {(lines == 1 ? "line" : "lines")}"] : Array.Empty<string>(),
            .. addIns > 0 ? [$"{addIns} {(addIns == 1 ? "add-in" : "add-ins")}"] : Array.Empty<string>(),
            .. sectionLines > 0 ? [$"{sectionLines} section {(sectionLines == 1 ? "line" : "lines")}"] : Array.Empty<string>(),
        ];
        return uses.Length == 1 ? uses[0] : $"{string.Join(", ", uses[..^1])} and {uses[^1]}";
    }
}
