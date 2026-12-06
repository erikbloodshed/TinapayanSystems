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

    /// <summary>What a move refused over lines saved since says: Batches reads them again as it shows the refusal.</summary>
    public const string LinesChangedText =
        "These lines were changed after Batches read them, so nothing was moved. Batches now shows them as they are.";

    public async Task PutInKitAsync(IReadOnlyCollection<KitTarget> targets, int? kitId, CancellationToken cancellationToken)
    {
        if (targets.Count == 0)
        {
            return;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // One turn for the checks and the writes, so no save lands between them.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (kitId is { } id && !await dbContext.Kits.AnyAsync(k => k.Id == id, cancellationToken))
        {
            throw new BusinessRuleException("That kit was deleted. Pick another.");
        }

        // The same stored line twice (two batches' lines of one sub-recipe) is one. Each kind is checked and put in the kit
        // on the context, which writes nothing until every one has passed.
        List<KitTarget> lines = [.. targets.DistinctBy(t => (t.Kind, t.OwnerId, t.Position))];
        await PutAsync(
            lines, KitTargetKind.SubRecipeLine, owners => dbContext.SubRecipeLines.Where(l => owners.Contains(l.SubRecipeId)),
            l => (l.SubRecipeId, l.SortOrder, l.IngredientId, l.KitId), l => l.KitId = kitId, cancellationToken);
        await PutAsync(
            lines, KitTargetKind.ProductAddIn, owners => dbContext.UsageAddInLines.Where(l => owners.Contains(l.UsageId)),
            l => (l.UsageId, l.SortOrder, l.IngredientId, l.KitId), l => l.KitId = kitId, cancellationToken);
        await PutAsync(
            lines, KitTargetKind.ProductSectionLine, owners => dbContext.UsageSectionLines.Where(l => owners.Contains(l.UsageId)),
            l => (l.UsageId, l.Position, l.SectionSubRecipeId, l.KitId), l => l.KitId = kitId, cancellationToken);
        await PutAsync(
            lines, KitTargetKind.MadeAddIn, owners => dbContext.IngredientAddInLines.Where(l => owners.Contains(l.IngredientId)),
            l => (l.IngredientId, l.SortOrder, l.AddInIngredientId, l.KitId), l => l.KitId = kitId, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await StampSavedAsync(dbContext, lines.SelectMany(t => t.Records), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Puts the stored lines of one kind that <paramref name="targets"/> name in the kit (<paramref name="putInKit"/>), on
    /// the context, unsaved: each must be the one line at its place, with the item and kit it was read with, or the move is
    /// refused as saved since.
    /// </summary>
    /// <param name="ofOwners">The lines of the owners given, tracked.</param>
    /// <param name="read">A line as a target names it: its owner and place, and its item and kit.</param>
    private static async Task PutAsync<TLine>(
        IEnumerable<KitTarget> targets,
        KitTargetKind kind,
        Func<List<int>, IQueryable<TLine>> ofOwners,
        Func<TLine, (int OwnerId, int Position, int ItemId, int? KitId)> read,
        Action<TLine> putInKit,
        CancellationToken cancellationToken)
    {
        List<KitTarget> ofKind = [.. targets.Where(t => t.Kind == kind)];
        if (ofKind.Count == 0)
        {
            return;
        }

        var stored = (await ofOwners([.. ofKind.Select(t => t.OwnerId).Distinct()]).ToListAsync(cancellationToken))
            .ToLookup(l => (read(l).OwnerId, read(l).Position));
        foreach (var target in ofKind)
        {
            if (stored[(target.OwnerId, target.Position)].ToList() is not [var line]
                || read(line).ItemId != target.ItemId
                || read(line).KitId != target.KitIdAsRead)
            {
                throw new SavedSinceException(LinesChangedText);
            }

            putInKit(line);
        }
    }

    /// <summary>
    /// Each of <paramref name="records"/> stamped as saved now, on the caller's context and in its transaction: a form that
    /// opened one before refuses to save over what was written (SavedVersionRules).
    /// </summary>
    private static async Task StampSavedAsync(TinapayanRMSDbContext dbContext, IEnumerable<RecordRef> records, CancellationToken cancellationToken)
    {
        var byKind = records.Distinct().ToLookup(r => r.Kind, r => r.Id);
        var now = dbContext.LocalNow();
        List<int> products = [.. byKind[RecordKind.Products]];
        List<int> subRecipes = [.. byKind[RecordKind.SubRecipes]];
        List<int> materials = [.. byKind[RecordKind.RawMaterials]];
        if (products.Count > 0)
        {
            await dbContext.Products.Where(p => products.Contains(p.Id)).ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, now), cancellationToken);
        }

        if (subRecipes.Count > 0)
        {
            await dbContext.SubRecipes.Where(s => subRecipes.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        }

        if (materials.Count > 0)
        {
            await dbContext.RawMaterials.Where(m => materials.Contains(m.Id)).ExecuteUpdateAsync(s => s.SetProperty(m => m.UpdatedAt, now), cancellationToken);
        }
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
