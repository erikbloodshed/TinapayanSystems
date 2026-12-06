using Dapper;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class SubRecipeRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : ISubRecipeRepository
{
    /// <summary>
    /// A product's id, name, category name, whether it's deleted and whether it's a composite, for each recipe usage of a
    /// sub-recipe.
    /// </summary>
    private const string RecipeLinksSql = """
        SELECT u.sub_recipe_id, p.id AS product_id, p.name AS product_name, c.name AS category_name, p.deleted_at, p.is_composite
        FROM product_sub_recipe_usages u
        JOIN products p ON p.id = u.product_id
        LEFT JOIN product_categories c ON c.id = p.category_id
        """;

    public async Task<IReadOnlyList<SubRecipe>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await dbContextFactory.ReadAsync(
            dbContext => SubRecipeReads.GetWithRoleAsync(
                dbContext, $"WHERE s.id IN ({DapperReads.IdsTable})\nORDER BY s.id", new { ids = DapperReads.IdList(ids) }, cancellationToken),
            cancellationToken);
    }

    /// <summary>With each one's owner, if a product owns it: that one can only be copied.</summary>
    public Task<IReadOnlyList<SubRecipe>> GetLinkableAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<SubRecipe>>(
            dbContext => SubRecipeReads.GetWithRoleAsync(
                dbContext,
                "WHERE EXISTS (SELECT 1 FROM sub_recipe_lines l WHERE l.sub_recipe_id = s.id) AND NOT r.is_packaging\nORDER BY s.name",
                null,
                cancellationToken),
            cancellationToken);

    public Task<IReadOnlyList<SubRecipe>> GetStandaloneAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(
            dbContext => SubRecipeReads.GetWithRoleAsync(dbContext, "WHERE s.owner_product_id IS NULL\nORDER BY s.name", null, cancellationToken),
            cancellationToken);

    /// <summary>The recipes linking a sub-recipe, and the products whose packaging links a set, in one query.</summary>
    public async Task<IReadOnlyDictionary<int, IReadOnlyList<LinkingProduct>>> GetStandaloneLinkedByAsync(CancellationToken cancellationToken) =>
        // A sub-recipe is either a recipe or a set, so no id is in both halves.
        ToLinkingProducts(await dbContextFactory.QueryAsync<LinkRow>(
            $"""
            {RecipeLinksSql}
            UNION ALL
            SELECT l.linked_sub_recipe_id AS sub_recipe_id, p.id AS product_id, p.name AS product_name, c.name AS category_name, p.deleted_at, p.is_composite
            FROM packaging_links l
            JOIN products p ON p.id = l.product_id
            LEFT JOIN product_categories c ON c.id = p.category_id
            WHERE l.linked_sub_recipe_id IS NOT NULL
            """,
            null,
            cancellationToken));

    public Task<IReadOnlyList<SubRecipePackagingLine>> GetPackagingLinesAsync(int subRecipeId, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(dbContext => RawMaterialReads.GetSetLinesAsync(dbContext, subRecipeId, cancellationToken), cancellationToken);

    public async Task<int> SaveStandaloneAsync(SubRecipe subRecipe, IReadOnlyList<RecipeLine> lines, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var stored = await StageStandaloneAsync(dbContext, subRecipe, isPackaging: false, cancellationToken);

        // Saved here so a new one has its id for its lines; SetLinesAsync checks them all before replacing any.
        SubRecipeRules.EnsureValidLines(lines);
        await dbContext.SaveChangesAsync(cancellationToken);
        await SubRecipeLineRepository.SetLinesAsync(dbContext, stored, lines, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return stored.Id;
    }

    public async Task<int> SaveStandalonePackagingAsync(
        SubRecipe subRecipe, IReadOnlyList<(int PackagingMaterialId, int? UnitOfMeasureId, decimal QtyPerSet)> lines, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var id = await SavePackagingSetAsync(dbContext, subRecipe, lines, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return id;
    }

    /// <summary>
    /// Saves a packaging set, new or saved, with its lines on the caller's context, which should hold a transaction,
    /// after every check SaveStandalonePackagingAsync makes. Returns its id. Also how a product's packaging lines move to
    /// the Sub-Recipes screen (PackagingLinkRepository.LinkNewSetAsync).
    /// </summary>
    internal static async Task<int> SavePackagingSetAsync(
        TinapayanRMSDbContext dbContext,
        SubRecipe subRecipe,
        IReadOnlyList<(int PackagingMaterialId, int? UnitOfMeasureId, decimal QtyPerSet)> lines,
        CancellationToken cancellationToken)
    {
        var stored = await StageStandaloneAsync(dbContext, subRecipe, isPackaging: true, cancellationToken);

        SubRecipeRules.EnsureValidPackagingLines(lines);
        await LineChecks.EnsureUsablePackagingAsync(dbContext, [.. lines.Select(l => (l.PackagingMaterialId, l.UnitOfMeasureId))], "packaging set line", cancellationToken);

        // Saved here so a new one has its id for its lines. A set is costed on read, so its stored totals stay 0.
        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.SubRecipePackagingLines.Where(l => l.SubRecipeId == stored.Id).ExecuteDeleteAsync(cancellationToken);
        dbContext.SubRecipePackagingLines.AddRange(lines.Select((l, index) => new SubRecipePackagingLine
        {
            SubRecipeId = stored.Id,
            PackagingMaterialId = l.PackagingMaterialId,
            UnitOfMeasureId = l.UnitOfMeasureId,
            QtyPerSet = l.QtyPerSet,
            SortOrder = index,
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return stored.Id;
    }

    /// <summary>
    /// A sub-recipe's name and role, checked and applied to a new or loaded entity on the caller's
    /// context, not yet saved: the name unique, the role of the kind being saved (the
    /// Packaging role for a set, any other for a recipe), and a saved one's kind unchanged.
    /// </summary>
    private static async Task<SubRecipe> StageStandaloneAsync(
        TinapayanRMSDbContext dbContext, SubRecipe subRecipe, bool isPackaging, CancellationToken cancellationToken)
    {
        var name = subRecipe.Name.Trim();
        if (name.Length == 0)
        {
            throw new BusinessRuleException("Every sub-recipe needs a name.");
        }

        var role = await dbContext.SubRecipeRoles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == subRecipe.RoleId, cancellationToken)
            ?? throw new BusinessRuleException("Every sub-recipe needs a role, and that role must still exist.");
        if (isPackaging && !role.IsPackaging)
        {
            throw new BusinessRuleException($"A packaging set goes in the Packaging role, not {role.Name}.");
        }

        if (!isPackaging)
        {
            SubRecipeRules.EnsureRecipeRole(role);
        }

        var otherNames = await dbContext.SubRecipes
            .Where(s => s.Id != subRecipe.Id)
            .Select(s => s.Name)
            .ToListAsync(cancellationToken);
        SubRecipeRules.EnsureStandaloneNameAvailable(name, otherNames);

        // The caller's entity is never attached, so a rolled-back save leaves no id on it.
        SubRecipe stored;
        if (subRecipe.Id == 0)
        {
            stored = new SubRecipe { Name = name, RoleId = subRecipe.RoleId, UpdatedAt = dbContext.LocalNow() };
            dbContext.SubRecipes.Add(stored);
        }
        else
        {
            stored = await dbContext.SubRecipes.Include(s => s.Role).Include(s => s.OwnerProduct).FirstOrDefaultAsync(s => s.Id == subRecipe.Id, cancellationToken)
                ?? throw new BusinessRuleException($"Sub-recipe {subRecipe.Id} does not exist.");

            // Not over a save made since the form opened it, by another PC: subRecipe.UpdatedAt is the time it opened, if it
            // says (a rename or a move from the list doesn't).
            SavedVersionRules.EnsureNotSavedSince(stored.Name, stored.UpdatedAt, subRecipe.UpdatedAt);
            stored.UpdatedAt = dbContext.LocalNow();

            if (stored.OwnerProduct is { } owner)
            {
                throw new BusinessRuleException($"{stored.Name} is {owner.Name}'s own. Change it in that product's recipe.");
            }

            SubRecipeRules.EnsureKindUnchanged(stored.Role!.IsPackaging, isPackaging);

            // Every product using it links it, and takes its new role and name with it.
            if (stored.RoleId != subRecipe.RoleId || !string.Equals(stored.Name, name, StringComparison.Ordinal))
            {
                await EnsureDistinctWhereLinkedAsync(dbContext, stored.Id, subRecipe.RoleId, name, cancellationToken);
            }

            // A composite that links it can only have sections in product-owned roles.
            if (stored.RoleId != subRecipe.RoleId
                && !role.IsProductOwned
                && await ProductComponentRepository.CompositesUsingRoleAsync(dbContext, stored.RoleId, stored.Id, cancellationToken) is [_, ..] composites)
            {
                throw new BusinessRuleException(
                    $"{ProductComponentRepository.NamesHave(composites)} {stored.Name} as a section, and a composite product can only "
                    + $"have sections in product-owned roles, which {role.Name} isn't. Take it out there first, or pick a product-owned role.");
            }

            // One on another section's lines in a product (a linked sponge in its dough) stays in a role that can go into one.
            if (stored.RoleId != subRecipe.RoleId
                && !role.CanGoIntoOtherSections
                && await ProductSubRecipeUsageRepository.ProductsWithSectionLinesInRoleAsync(dbContext, stored.RoleId, stored.Id, cancellationToken) is [_, ..] products)
            {
                throw new BusinessRuleException(
                    $"{ProductComponentRepository.NamesHave(products)} {stored.Name} on another section's lines, and Settings → Roles doesn't let "
                    + $"a {role.Name} section go into another. Take it off those lines first, or pick a role that can.");
            }

            // A section's place is among its role's sections (ProductSubRecipeUsage.SortOrder): in another role, every
            // product linking it has it last there, as the Products form does (ProductUsageEdit.SortOrderIn), until a tab
            // is dragged. Written in the save's transaction, so a refused save leaves it.
            if (stored.RoleId != subRecipe.RoleId)
            {
                await dbContext.ProductSubRecipeUsages
                    .Where(u => u.SubRecipeId == stored.Id && u.SortOrder != 0)
                    .ExecuteUpdateAsync(set => set.SetProperty(u => u.SortOrder, 0), cancellationToken);
            }

            stored.Name = name;
            stored.RoleId = subRecipe.RoleId;
        }

        return stored;
    }

    public Task MoveAsync(IReadOnlyCollection<SubRecipeMove> moves, CancellationToken cancellationToken) =>
        MoveAsync(moves, [], cancellationToken);

    public async Task MoveAsync(IReadOnlyCollection<SubRecipeMove> moves, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        if (moves.Count == 0)
        {
            return;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        // Saved one at a time, inside the transaction: each check reads the database, so two a product links that move
        // into the same role are checked against each other.
        foreach (var move in moves)
        {
            await RestageAsync(dbContext, move.SubRecipeId, name: null, move.RoleId, checks, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public Task RenameAsync(int id, string name, CancellationToken cancellationToken) =>
        RenameAsync(id, name, [], cancellationToken);

    public async Task RenameAsync(int id, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // One turn for the check and the write, so no save lands between them.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await RestageAsync(dbContext, id, name, roleId: null, checks, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// A saved sub-recipe with a new name or role and everything else as it is, through every check a Save of the form
    /// makes (StageStandaloneAsync), not yet saved: its check among <paramref name="checks"/>, when a tab holds it with
    /// unsaved changes, says when that form opened it, as the form's own Save does.
    /// </summary>
    private static async Task RestageAsync(
        TinapayanRMSDbContext dbContext, int id, string? name, int? roleId, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        var stored = await dbContext.SubRecipes
            .Where(s => s.Id == id)
            .Select(s => new { s.Name, s.RoleId, s.Role!.IsPackaging })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Sub-recipe {id} does not exist.");

        await StageStandaloneAsync(
            dbContext,
            new SubRecipe
            {
                Id = id,
                Name = name ?? stored.Name,
                RoleId = roleId ?? stored.RoleId,
                UpdatedAt = checks.FirstOrDefault(c => c.RecordId == id)?.OpenedSavedAt,
            },
            stored.IsPackaging,
            cancellationToken);
    }

    public async Task DeleteStandaloneAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var stored = await dbContext.SubRecipes.Where(s => s.Id == id).Select(s => new { s.Name, OwnerName = s.OwnerProduct!.Name }).FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Sub-recipe {id} does not exist.");
        if (stored.OwnerName is { } ownerName)
        {
            throw new BusinessRuleException($"{stored.Name} is {ownerName}'s own. Remove it from that product's recipe instead.");
        }

        var name = stored.Name;

        // A made ingredient made from it keeps its recipe here (Restrict, refused first by name).
        SubRecipeRules.EnsureNoMadeIngredientMadeFrom(
            name, await dbContext.RawMaterials.Where(m => m.SubRecipeId == id).OrderBy(m => m.Name).Select(m => m.Name).ToListAsync(cancellationToken));

        // A saved batch of it would go with it (Cascade, for a product's own taken out of its recipe): refused here by name.
        ProductionBatchRules.EnsureNoneMadeOf(
            name, await dbContext.ProductionBatches.Where(b => b.SubRecipeId == id).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync(cancellationToken));

        // Every product using a sub-recipe links it: a recipe through a usage, a set through a packaging link, its
        // packaging per piece's or its bulk packaging's (once for a product linking it for both).
        await EnsureNoneLinkedElsewhereAsync(dbContext, u => u.SubRecipeId == id, cancellationToken);
        var setLinkedBy = await dbContext.PackagingLinks
            .Where(l => l.LinkedSubRecipeId == id)
            .Select(l => new LinkRow(id, l.ProductId, l.Product!.Name, null, l.Product.DeletedAt, l.Product.IsComposite))
            .ToListAsync(cancellationToken);
        if (setLinkedBy.Count > 0)
        {
            SubRecipeRules.EnsureNotLinkedElsewhere(name, [.. setLinkedBy.Select(l => l.ListedName).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)]);
        }

        // Its lines go with it (Cascade).
        await dbContext.SubRecipes.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<MadeIngredientUse>>> GetMadeIngredientsBySubRecipeAsync(CancellationToken cancellationToken)
    {
        var made = await dbContextFactory.QueryAsync<MadeFromRow>(
            "SELECT m.sub_recipe_id, m.id, m.name FROM raw_materials m WHERE m.sub_recipe_id IS NOT NULL ORDER BY m.sub_recipe_id, m.id",
            null,
            cancellationToken);
        return made
            .GroupBy(m => m.SubRecipeId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<MadeIngredientUse>)[.. g.Select(m => new MadeIngredientUse(m.Id, m.Name)).OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)]);
    }

    /// <summary>A made ingredient and the sub-recipe it's made from.</summary>
    private sealed record MadeFromRow(int SubRecipeId, int Id, string Name);

    public async Task<int> AddMadeIngredientAsync(int id, MadeIngredientDraft made, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var subRecipe = await dbContext.SubRecipes
            .Where(s => s.Id == id)
            .Select(s => new { s.Name, OwnerName = s.OwnerProduct!.Name, s.Role!.IsPackaging })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Sub-recipe {id} does not exist.");
        if (subRecipe.OwnerName is { } ownerName)
        {
            throw new BusinessRuleException($"{subRecipe.Name} is {ownerName}'s own. Move it to In-House from that product's recipe instead.");
        }

        SubRecipeRules.EnsureLinkableByMadeIngredient(subRecipe.Name, ownerName: null, subRecipe.IsPackaging);

        var name = made.Name.Trim();
        SubRecipeRules.EnsureValidMadeIngredientName(name, await dbContext.RawMaterials.AnyAsync(m => m.Name == name, cancellationToken));
        if (!await dbContext.RawMaterialCategories.AnyAsync(c => c.Id == made.CategoryId, cancellationToken))
        {
            throw new BusinessRuleException("The category to put the made ingredient in no longer exists.");
        }

        // The recipe stays here as it is, the one place it's written, and every product linking it is left alone.
        var ingredientId = await RawMaterialRepository.AddMadeAsync(dbContext, made with { Name = name }, id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ingredientId;
    }

    /// <summary>
    /// For each sub-recipe matching <paramref name="subRecipeFilter"/> (applied to its usages) that a
    /// product uses, the names of those products. One query.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<int, IReadOnlyList<string>>> GetLinkedByAsync(
        TinapayanRMSDbContext dbContext,
        System.Linq.Expressions.Expression<Func<ProductSubRecipeUsage, bool>> subRecipeFilter,
        CancellationToken cancellationToken)
    {
        var links = await dbContext.ProductSubRecipeUsages
            .Where(subRecipeFilter)
            .Select(u => new LinkRow(u.SubRecipeId, u.ProductId, u.Product!.Name, null, u.Product.DeletedAt, u.Product.IsComposite))
            .ToListAsync(cancellationToken);

        return ToLinkedBy(links);
    }

    /// <summary>A product linking a sub-recipe. One in the Deleted folder still holds it, and is named as deleted.</summary>
    private sealed record LinkRow(int SubRecipeId, int ProductId, string ProductName, string? CategoryName, DateTime? DeletedAt, bool IsComposite)
    {
        public string ListedName => ProductRules.ListedName(ProductName, DeletedAt is not null);
    }

    /// <summary>Each sub-recipe's linking products' names, alphabetically.</summary>
    private static Dictionary<int, IReadOnlyList<string>> ToLinkedBy(IEnumerable<LinkRow> links) =>
        links
            .GroupBy(l => l.SubRecipeId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(l => l.ListedName).Order(StringComparer.CurrentCultureIgnoreCase)]);

    /// <summary>Each sub-recipe's linking products, alphabetically, each once however many of its usages link it.</summary>
    private static Dictionary<int, IReadOnlyList<LinkingProduct>> ToLinkingProducts(IEnumerable<LinkRow> links) =>
        links
            .GroupBy(l => l.SubRecipeId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<LinkingProduct>)
            [
                .. g.DistinctBy(l => l.ProductId)
                    .Select(l => new LinkingProduct(l.ProductId, l.ListedName, l.CategoryName, l.IsComposite))
                    .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
            ]);

    /// <summary>
    /// Refuses to go on while a product links a sub-recipe matching
    /// <paramref name="subRecipeFilter"/>, naming the first such sub-recipe and every product linking
    /// it (SubRecipeRules.EnsureNotLinkedElsewhere).
    /// </summary>
    internal static async Task EnsureNoneLinkedElsewhereAsync(
        TinapayanRMSDbContext dbContext,
        System.Linq.Expressions.Expression<Func<ProductSubRecipeUsage, bool>> subRecipeFilter,
        CancellationToken cancellationToken)
    {
        var linkedBy = await GetLinkedByAsync(dbContext, subRecipeFilter, cancellationToken);
        if (linkedBy.Count == 0)
        {
            return;
        }

        var (subRecipeId, productNames) = linkedBy.First();
        var name = await dbContext.SubRecipes.Where(s => s.Id == subRecipeId).Select(s => s.Name).FirstAsync(cancellationToken);
        SubRecipeRules.EnsureNotLinkedElsewhere(name, productNames);
    }

    /// <summary>
    /// Refuses a new role or name for a sub-recipe products link when a recipe linking it could no longer tell its
    /// sections apart (SubRecipeRules.EnsureSectionsDistinct): every link takes the role and name with it, and a name
    /// can read like another's there once the product's own name is taken off it (SubRecipeRules.SectionLabel).
    /// </summary>
    internal static async Task EnsureDistinctWhereLinkedAsync(
        TinapayanRMSDbContext dbContext, int subRecipeId, int roleId, string name, CancellationToken cancellationToken)
    {
        var linkingProductIds = await dbContext.ProductSubRecipeUsages
            .Where(u => u.SubRecipeId == subRecipeId)
            .Select(u => u.ProductId)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (linkingProductIds.Count == 0)
        {
            return;
        }

        // Every section of those recipes, with what each goes by: its role, and its name.
        var sections = await dbContext.ProductSubRecipeUsages
            .AsNoTracking()
            .Include(u => u.Product)
            .Include(u => u.SubRecipe)
            .ThenInclude(s => s!.Role)
            .Where(u => linkingProductIds.Contains(u.ProductId))
            .ToListAsync(cancellationToken);
        var roleName = await dbContext.SubRecipeRoles.Where(r => r.Id == roleId).Select(r => r.Name).FirstAsync(cancellationToken);

        foreach (var recipe in sections.GroupBy(u => u.ProductId))
        {
            SubRecipeRules.EnsureSectionsDistinct(
                [
                    .. recipe.Select(u => u.SubRecipeId == subRecipeId
                        ? (roleId, roleName, (string?)SubRecipeRules.SectionLabel(name, u.Product!.Name, roleName))
                        : (u.SubRecipe!.RoleId, u.SubRecipe.Role!.Name, SubRecipeRules.LabelIn(u.SubRecipe, u.ProductId, u.Product!.Name, u.SubRecipe.Role.Name))),
                ],
                $"{recipe.First().Product!.Name}, which links this sub-recipe,");
        }
    }

    /// <summary>
    /// Gives each sub-recipe (tracked on the caller's context) the name it's paired with, made unique against every
    /// other (SubRecipeRules.UniqueStandaloneName). Each first takes a name no one could have, so two can swap names
    /// in one go without the unique index refusing the first halfway.
    /// </summary>
    internal static async Task RenameAsync(
        TinapayanRMSDbContext dbContext, IReadOnlyList<(SubRecipe SubRecipe, string Name)> renames, CancellationToken cancellationToken)
    {
        if (renames.Count == 0)
        {
            return;
        }

        foreach (var (subRecipe, _) in renames)
        {
            subRecipe.Name = $"~{Guid.NewGuid():N}";
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        List<int> renamedIds = [.. renames.Select(r => r.SubRecipe.Id)];
        List<string> taken = await dbContext.SubRecipes.Where(s => !renamedIds.Contains(s.Id)).Select(s => s.Name).ToListAsync(cancellationToken);
        foreach (var (subRecipe, name) in renames)
        {
            subRecipe.Name = SubRecipeRules.UniqueStandaloneName(name, taken);
            taken.Add(subRecipe.Name);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The name each of <paramref name="owned"/> (tracked, with their roles and owners) should have, from
    /// <paramref name="nameOf"/>, given where it differs: after its product or its role was renamed, so its name goes on
    /// reading "Cheese Roll Filling: Cheese".
    /// </summary>
    internal static Task ResyncOwnedNamesAsync(
        TinapayanRMSDbContext dbContext, IEnumerable<SubRecipe> owned, Func<SubRecipe, string> nameOf, CancellationToken cancellationToken) =>
        RenameAsync(
            dbContext,
            [.. owned.Select(s => (SubRecipe: s, Name: nameOf(s))).Where(r => !string.Equals(r.SubRecipe.Name, r.Name, StringComparison.Ordinal))],
            cancellationToken);

    /// <summary>
    /// The sub-recipes on the Sub-Recipes screen in <paramref name="roleId"/> that making it product-owned would
    /// give to a product: the ones exactly one product's recipe uses, and no made ingredient is made from (it uses the
    /// recipe too, and can only be made from one kept here).
    /// </summary>
    internal static IQueryable<SubRecipe> SingleUse(TinapayanRMSDbContext dbContext, int roleId) =>
        dbContext.SubRecipes.Where(s =>
            s.OwnerProductId == null
            && s.RoleId == roleId
            && dbContext.ProductSubRecipeUsages.Count(u => u.SubRecipeId == s.Id) == 1
            && !dbContext.RawMaterials.Any(m => m.SubRecipeId == s.Id));

    /// <summary>
    /// A role made product-owned: each of its sub-recipes on the Sub-Recipes screen that exactly one product uses
    /// becomes that product's own, keeping its name and the label it went by there as its section name. The product's
    /// add-ins on it go into its lines, after its own, since the recipe is the product's alone now (an add-in is never one
    /// of its ingredients: ProductRules.EnsureValidAddIns).
    /// </summary>
    internal static async Task AdoptSingleUseAsync(TinapayanRMSDbContext dbContext, int roleId, CancellationToken cancellationToken)
    {
        var adopted = await SingleUse(dbContext, roleId).ToListAsync(cancellationToken);
        if (adopted.Count == 0)
        {
            return;
        }

        List<int> ids = [.. adopted.Select(s => s.Id)];
        var usages = await dbContext.ProductSubRecipeUsages
            .AsNoTracking()
            .Where(u => ids.Contains(u.SubRecipeId))
            .ToDictionaryAsync(u => u.SubRecipeId, cancellationToken);
        List<int> usageIds = [.. usages.Values.Select(u => u.Id)];
        List<int> productIds = [.. usages.Values.Select(u => u.ProductId).Distinct()];
        var productNames = await dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var roleName = await dbContext.SubRecipeRoles.Where(r => r.Id == roleId).Select(r => r.Name).FirstAsync(cancellationToken);
        var addIns = (await dbContext.UsageAddInLines
                .AsNoTracking()
                .Where(l => usageIds.Contains(l.UsageId))
                .OrderBy(l => l.SortOrder).ThenBy(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.UsageId);

        foreach (var subRecipe in adopted)
        {
            var usage = usages[subRecipe.Id];
            subRecipe.OwnerProductId = usage.ProductId;
            subRecipe.SectionName = SubRecipeRules.StoredSectionName(
                SubRecipeRules.SectionLabel(subRecipe.Name, productNames[usage.ProductId], roleName), roleName);

            if (addIns[usage.Id].Any())
            {
                var lines = await dbContext.SubRecipeLines
                    .AsNoTracking()
                    .Where(l => l.SubRecipeId == subRecipe.Id)
                    .OrderBy(l => l.SortOrder).ThenBy(l => l.Id)
                    .ToListAsync(cancellationToken);
                await SubRecipeLineRepository.SetLinesAsync(
                    dbContext,
                    subRecipe,
                    [
                        .. lines.Select(l => new RecipeLine(l.IngredientId, l.Grams, l.IsFormulaBase, l.AuthoredBakersPercent, l.KitId)),
                        .. addIns[usage.Id].Select(l => new RecipeLine(l.IngredientId, l.Grams, KitId: l.KitId)),
                    ],
                    cancellationToken);
                await dbContext.UsageAddInLines.Where(l => l.UsageId == usage.Id).ExecuteDeleteAsync(cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// A role no longer product-owned: every sub-recipe products own in it goes to the Sub-Recipes screen, and its
    /// product links it from there, where it goes by its name. Its name already is one no other has.
    /// </summary>
    internal static Task ReleaseOwnedAsync(TinapayanRMSDbContext dbContext, int roleId, CancellationToken cancellationToken) =>
        dbContext.SubRecipes
            .Where(s => s.RoleId == roleId && s.OwnerProductId != null)
            .ExecuteUpdateAsync(
                set => set.SetProperty(s => s.OwnerProductId, (int?)null).SetProperty(s => s.SectionName, (string?)null), cancellationToken);
}
