using Dapper;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;


namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class ProductSubAssemblyUsageRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IProductSubAssemblyUsageRepository
{
    public Task<IReadOnlyList<ProductSubAssemblyUsage>> GetForProductAsync(int productId, CancellationToken cancellationToken) =>
        GetUsagesAsync("u.product_id = @productId", new { productId }, cancellationToken);

    public async Task<IReadOnlyList<ProductSubAssemblyUsage>> GetForProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken) =>
        productIds.Count == 0
            ? []
            : await GetUsagesAsync($"u.product_id IN ({DapperReads.IdsTable})", new { ids = DapperReads.IdList(productIds) }, cancellationToken);

    private Task<IReadOnlyList<ProductSubAssemblyUsage>> GetUsagesAsync(string filter, object parameters, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<ProductSubAssemblyUsage>>(
            async dbContext => (await dbContext.Connection().QueryAsync<ProductSubAssemblyUsage, SubAssembly, SubAssemblyRole, Product?, ProductSubAssemblyUsage>(
                dbContext.Command(
                    $"""
                    SELECT {Columns.Of<ProductSubAssemblyUsage>("u")}, {SubAssemblyReads.ColumnsWithRole}
                    FROM product_sub_assembly_usages u
                    JOIN sub_assemblies s ON s.id = u.sub_assembly_id
                    {SubAssemblyReads.RoleJoin}
                    WHERE {filter}
                    ORDER BY u.product_id, u.id
                    """,
                    parameters,
                    cancellationToken),
                (usage, subAssembly, role, owner) =>
                {
                    usage.SubAssembly = SubAssemblyReads.WithRole(subAssembly, role, owner);
                    return usage;
                },
                splitOn: "Id,Id,Id")).AsList(),
            cancellationToken);

    public Task<UsageLines> GetLinesForProductAsync(int productId, CancellationToken cancellationToken) =>
        GetLinesAsync("u.product_id = @productId", new { productId }, cancellationToken);

    public async Task<UsageLines> GetLinesForProductsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken) =>
        productIds.Count == 0
            ? UsageLines.None
            : await GetLinesAsync($"u.product_id IN ({DapperReads.IdsTable})", new { ids = DapperReads.IdList(productIds) }, cancellationToken);

    // One command of three reads: the add-ins, the ingredients they use (every add-in is priced from its
    // BufferedCostPerBaseUnit on read), and the lines that are sections, so a product's read sends no more commands for them.
    private Task<UsageLines> GetLinesAsync(string filter, object parameters, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(
            async dbContext =>
            {
                await using var reads = await dbContext.Connection().QueryMultipleAsync(
                    dbContext.Command(
                        $"""
                        SELECT {Columns.Of<UsageAddInLine>("l")}
                        FROM usage_add_in_lines l
                        JOIN product_sub_assembly_usages u ON u.id = l.usage_id
                        WHERE {filter}
                        ORDER BY u.product_id, l.sort_order, l.id;
                        SELECT {Columns.Of<RawMaterial>("i")}
                        FROM raw_materials i
                        WHERE i.id IN (
                            SELECT l.ingredient_id
                            FROM usage_add_in_lines l
                            JOIN product_sub_assembly_usages u ON u.id = l.usage_id
                            WHERE {filter});
                        SELECT {Columns.Of<UsageSectionLine>("l")}
                        FROM usage_section_lines l
                        JOIN product_sub_assembly_usages u ON u.id = l.usage_id
                        WHERE {filter}
                        ORDER BY u.product_id, l.position, l.id
                        """,
                        parameters,
                        cancellationToken));
                var addIns = (await reads.ReadAsync<UsageAddInLine>()).AsList();
                var ingredients = (await reads.ReadAsync<RawMaterial>()).ToDictionary(i => i.Id);
                var sectionLines = (await reads.ReadAsync<UsageSectionLine>()).AsList();
                foreach (var addIn in addIns)
                {
                    addIn.Ingredient = ingredients[addIn.IngredientId];
                }

                return new UsageLines(addIns, sectionLines);
            },
            cancellationToken);

    /// <summary>
    /// A product's recipe as its own screen saves it, linking nothing that's another product's own but what it already links;
    /// the product whose own section it relined is saved by it too (<see cref="StampOwnersOfRelinedAsync"/>).
    /// </summary>
    internal static async Task SetRecipeAsync(TinapayanRMSDbContext dbContext, int productId, RecipeDraft recipe, CancellationToken cancellationToken)
    {
        await EnsureOwnershipNotChangedSinceAsync(dbContext, productId, recipe, cancellationToken);
        await EnsureLinkedLinesNotSavedSinceAsync(dbContext, recipe, cancellationToken);
        await SetRecipeAsync(dbContext, productId, recipe, linksOthersOwn: false, cancellationToken);
        await StampOwnersOfRelinedAsync(dbContext, productId, recipe, cancellationToken);
    }

    /// <summary>
    /// Before anything of the recipe is written: whose each sub-assembly is, is as the recipe has it. A role's
    /// Product-owned changed in Settings moves them without a save of the product, so its saved time can't say. One the
    /// recipe keeps as the product's own can have gone to the Sub-Assemblies screen; one it links, or linked and took out
    /// (RecipeDraft.OwnTaken), can have become the product's own, which SetRecipeAsync would delete as one taken out.
    /// </summary>
    private static async Task EnsureOwnershipNotChangedSinceAsync(
        TinapayanRMSDbContext dbContext, int productId, RecipeDraft recipe, CancellationToken cancellationToken)
    {
        List<int> keptOwnIds = [.. recipe.New.Where(n => n.Id > 0).Select(n => n.Id)];
        var stored = await dbContext.SubAssemblies
            .Where(s => keptOwnIds.Contains(s.Id)
                || (s.OwnerProductId == productId
                    && dbContext.ProductSubAssemblyUsages.Any(u => u.ProductId == productId && u.SubAssemblyId == s.Id)))
            .Select(s => new { s.Id, s.Name, s.OwnerProductId })
            .ToListAsync(cancellationToken);
        foreach (var subAssembly in stored)
        {
            if (subAssembly.OwnerProductId is null)
            {
                throw SavedVersionRules.OwnershipChanged(subAssembly.Id, subAssembly.Name, isOwnNow: false);
            }

            if (subAssembly.OwnerProductId == productId
                && !keptOwnIds.Contains(subAssembly.Id)
                && (recipe.Linked.Any(l => l.SubAssemblyId == subAssembly.Id) || recipe.OwnTaken?.Contains(subAssembly.Id) == false))
            {
                throw SavedVersionRules.OwnershipChanged(subAssembly.Id, subAssembly.Name, isOwnNow: true);
            }
        }
    }

    /// <summary>
    /// Before anything of the recipe is written, and after the writes' lock: each linked one the form changed the lines of
    /// still has the lines it changed (SavedVersionRules.EnsureLinesNotSavedSince).
    /// </summary>
    private static async Task EnsureLinkedLinesNotSavedSinceAsync(
        TinapayanRMSDbContext dbContext, RecipeDraft recipe, CancellationToken cancellationToken)
    {
        List<LinkedUsageDraft> changed = [.. recipe.Linked.Where(l => l is { Lines: not null, LinesTaken: not null })];
        if (changed.Count == 0)
        {
            return;
        }

        List<int> ids = [.. changed.Select(l => l.SubAssemblyId)];
        var names = await dbContext.SubAssemblies.Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var stored = (await dbContext.SubAssemblyLines
                .AsNoTracking()
                .Where(l => ids.Contains(l.SubAssemblyId))
                .OrderBy(l => l.SortOrder)
                .ThenBy(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.SubAssemblyId, l => new RecipeLine(l.IngredientId, l.Grams, l.IsFormulaBase, l.AuthoredBakersPercent));

        // One deleted since is SetRecipeAsync's to refuse.
        foreach (var link in changed)
        {
            if (names.TryGetValue(link.SubAssemblyId, out var name))
            {
                SavedVersionRules.EnsureLinesNotSavedSince(name, [.. stored[link.SubAssemblyId]], link.LinesTaken);
            }
        }
    }

    /// <summary>
    /// A variant's Save that changes the lines of a section that's its source's own has saved the source's recipe, so it
    /// stamps the source as saved (Product.UpdatedAt), as relining stamps the sub-assembly: the source's form reads itself
    /// again with nothing typed, and with something typed its Save is refused (SavedVersionRules), since it writes every
    /// section of its own as the form holds it.
    /// </summary>
    private static async Task StampOwnersOfRelinedAsync(
        TinapayanRMSDbContext dbContext, int productId, RecipeDraft recipe, CancellationToken cancellationToken)
    {
        List<int> relinedIds = [.. recipe.Linked.Where(l => l.Lines is not null).Select(l => l.SubAssemblyId)];
        if (relinedIds.Count == 0)
        {
            return;
        }

        var now = dbContext.LocalNow();
        await dbContext.Products
            .Where(p => p.Id != productId && dbContext.SubAssemblies.Any(s => s.OwnerProductId == p.Id && relinedIds.Contains(s.Id)))
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.UpdatedAt, now), cancellationToken);
    }

    /// <summary>
    /// Replaces the product's recipe on the caller's context, which should hold a transaction: its usages, one for each
    /// sub-assembly <paramref name="recipe"/> links and one for each section whose lines it edits (RecipeDraft.New).
    /// Such a section in a product-owned role (SubAssemblyRole.IsProductOwned), or a new one placed SectionPlacement.ProductsOwn
    /// (an unlinked one), is the product's own sub-assembly, added or rewritten in place; in any other role a new one is kept
    /// on the Sub-Assemblies screen and linked, and one of its own moved there out of a product-owned role is released to
    /// it. One placed SectionPlacement.MoveToSubAssemblies goes to the Sub-Assemblies screen and is linked, whatever its
    /// role, and so does one placed MoveToInHouse, which a new made ingredient is then made from (Move to In-House).
    /// Either is named after the product and its role (SubAssemblyRules.StandaloneNameFor, made unique). One of its own the recipe no longer lists is deleted; one on the
    /// Sub-Assemblies screen is kept. A linked one carrying new lines (LinkedUsageDraft.Lines) is relined where it's kept,
    /// for every product linking it. Every check runs before anything is written: the sections' lines, names and piece
    /// sizes, that a saved one is the product's own, that no section is a packaging set, that nothing newly linked is
    /// another product's own (unless <paramref name="linksOthersOwn"/>), that none of its own the recipe drops is linked
    /// by another product, sections in one role told apart by their names, and add-ins.
    /// </summary>
    /// <param name="linksOthersOwn">
    /// Create Variant's recipe, which links its source's own sub-assemblies. Only a variant links another product's own;
    /// the links it's made with stay through every later save of it, and a dropped one can't be linked again.
    /// </param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1502:Avoid excessive complexity", Justification = "Baseline of 2026-11-20 (ADR 0004): split it when it next changes for another reason.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1506:Avoid excessive class coupling", Justification = "Baseline of 2026-11-20 (ADR 0004): split it when it next changes for another reason.")]
    internal static async Task SetRecipeAsync(
        TinapayanRMSDbContext dbContext, int productId, RecipeDraft recipe, bool linksOthersOwn, CancellationToken cancellationToken)
    {
        foreach (var section in recipe.New)
        {
            SubAssemblyRules.EnsureValidLines(section.Lines);
            SubAssemblyRules.EnsureValidSectionName(section.SectionName);
        }

        foreach (var link in recipe.Linked)
        {
            if (link.Lines is { } lines)
            {
                SubAssemblyRules.EnsureValidLines(lines);
            }
        }

        // A new sub-assembly has no id yet: a negative stand-in keeps it distinct from every other.
        ProductRules.EnsureValidUsages(
        [
            .. recipe.New.Select((n, i) => (n.Id > 0 ? n.Id : -(i + 1), n.AuthoredValue)),
            .. recipe.Linked.Select(l => (l.SubAssemblyId, l.AuthoredValue)),
        ]);

        // Read in the caller's transaction, so a product added or renamed by the same save is named as it now is.
        var productName = await dbContext.Products
            .Where(p => p.Id == productId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Product {productId} does not exist.");

        var roleIds = recipe.New.Select(n => n.RoleId).Distinct().ToList();
        var roles = await dbContext.SubAssemblyRoles.AsNoTracking().Where(r => roleIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, cancellationToken);
        if (roleIds.Count != roles.Count)
        {
            throw new BusinessRuleException("Every sub-assembly needs a role, and that role must still exist.");
        }

        foreach (var role in roles.Values)
        {
            SubAssemblyRules.EnsureRecipeRole(role);
        }

        // Tracked: the ones kept are rewritten in place.
        var existingOwned = await dbContext.SubAssemblies
            .Include(s => s.Role)
            .Where(s => s.OwnerProductId == productId)
            .ToDictionaryAsync(s => s.Id, cancellationToken);
        foreach (var section in recipe.New.Where(n => n.Id > 0 && !existingOwned.ContainsKey(n.Id)))
        {
            throw new BusinessRuleException(
                $"Sub-assembly {section.Id} isn't one of this product's own any more. Revert the product to see its recipe as it's saved now.");
        }

        var linkedIds = recipe.Linked.Select(l => l.SubAssemblyId).ToList();
        var linkedSubAssemblies = await dbContext.SubAssemblies
            .AsNoTracking()
            .Include(s => s.Role)
            .Include(s => s.OwnerProduct)
            .Where(s => linkedIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        // Another product's own already linked here came from Create Variant, and stays linked.
        HashSet<int> alreadyLinkedIds = linksOthersOwn
            ? []
            : [.. await dbContext.ProductSubAssemblyUsages.Where(u => u.ProductId == productId).Select(u => u.SubAssemblyId).ToListAsync(cancellationToken)];
        foreach (var id in linkedIds)
        {
            if (!linkedSubAssemblies.TryGetValue(id, out var linked))
            {
                throw new BusinessRuleException($"Sub-assembly {id} does not exist.");
            }

            // A packaging set is linked by the product's packaging, never as a recipe section; a product's own is copied,
            // except by its variants.
            SubAssemblyRules.EnsureRecipeRole(linked.Role!);
            if (!linksOthersOwn && !alreadyLinkedIds.Contains(id))
            {
                SubAssemblyRules.EnsureLinkable(linked.Name, linked.OwnerProduct?.Name);
            }
        }

        SubAssemblyRules.EnsureSectionsDistinct(
        [
            .. recipe.New.Select(n => (n.RoleId, roles[n.RoleId].Name, SubAssemblyRules.NormalizeName(n.SectionName))),
            .. recipe.Linked.Select(l => linkedSubAssemblies[l.SubAssemblyId])
                .Select(s => (s.RoleId, s.Role!.Name, SubAssemblyRules.LabelIn(s, productId, productName, s.Role.Name))),
        ]);

        // A section on another's lines is one of this recipe's, in a role that can go into another, once there, with grams,
        // and never round on its own; each is named by its id, or a new one's stand-in (RecipeDraft.SectionIdOf).
        ProductRules.EnsureValidSectionLines(
        [
            .. recipe.New.Select((n, i) => (
                RecipeDraft.SectionIdOf(n.Id, i),
                SubAssemblyRules.NormalizeName(n.SectionName) is { } label ? $"{roles[n.RoleId].Name}: {label}" : roles[n.RoleId].Name,
                roles[n.RoleId].Name,
                roles[n.RoleId].CanGoIntoOtherSections,
                (IReadOnlyList<(int, decimal)>)[.. n.SectionLines.Select(l => (l.SectionId, l.Grams))])),
            .. recipe.Linked.Select(l => (
                l.SubAssemblyId,
                linkedSubAssemblies[l.SubAssemblyId].Name,
                linkedSubAssemblies[l.SubAssemblyId].Role!.Name,
                linkedSubAssemblies[l.SubAssemblyId].Role!.CanGoIntoOtherSections,
                (IReadOnlyList<(int, decimal)>)[.. l.SectionLines.Select(line => (line.SectionId, line.Grams))])),
        ]);

        // Add-ins go on top of a linked recipe, so they're only for what it doesn't already have: its lines as this save
        // leaves them, the new ones where they're changed here. Checked here, before anything is written; SetLinesAsync
        // checks them again as it writes them, after the new lines.
        if (recipe.Linked.Any(l => l.AddIns.Count > 0))
        {
            var storedIngredientIds = (await dbContext.SubAssemblyLines
                    .Where(l => linkedIds.Contains(l.SubAssemblyId))
                    .Select(l => new { l.SubAssemblyId, l.IngredientId })
                    .ToListAsync(cancellationToken))
                .ToLookup(l => l.SubAssemblyId, l => l.IngredientId);
            var baseIngredientIds = recipe.Linked.ToDictionary(
                l => l.SubAssemblyId,
                l => l.Lines?.Select(line => line.IngredientId).ToList() ?? [.. storedIngredientIds[l.SubAssemblyId]]);

            var addInIds = recipe.Linked.SelectMany(l => l.AddIns.Select(a => a.IngredientId)).Distinct().ToList();
            var addInNames = await dbContext.RawMaterials
                .Where(m => addInIds.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, m => m.Name, cancellationToken);

            foreach (var link in recipe.Linked.Where(l => l.AddIns.Count > 0))
            {
                ProductRules.EnsureValidAddIns(
                    [.. link.AddIns.Select(a => (a.IngredientId, a.Grams, addInNames.GetValueOrDefault(a.IngredientId, $"Ingredient {a.IngredientId}")))],
                    linkedSubAssemblies[link.SubAssemblyId].Name,
                    [.. baseIngredientIds[link.SubAssemblyId]]);
            }
        }

        // A section moving to In-House goes to the Sub-Assemblies screen, with a made ingredient made from it under a raw
        // material name no other has, not even another moving in this save, in a Made category.
        List<MadeIngredientDraft> toMade = [.. recipe.New.Select(n => n.Placement).OfType<SectionPlacement.MoveToInHouse>().Select(p => p.Ingredient)];
        if (toMade.Count > 0)
        {
            List<string> newNames = [.. toMade.Select(m => m.Name.Trim())];
            HashSet<string> taken = new(
                await dbContext.RawMaterials.Where(m => newNames.Contains(m.Name)).Select(m => m.Name).ToListAsync(cancellationToken),
                StringComparer.OrdinalIgnoreCase);
            foreach (var made in toMade)
            {
                var name = made.Name.Trim();
                SubAssemblyRules.EnsureValidMadeIngredientName(name, !taken.Add(name));
            }

            List<int> categoryIds = [.. toMade.Select(m => m.CategoryId).Distinct()];
            if (await dbContext.RawMaterialCategories.CountAsync(c => categoryIds.Contains(c.Id), cancellationToken) < categoryIds.Count)
            {
                throw new BusinessRuleException("The category to put the made ingredient in no longer exists.");
            }
        }

        // One of its own the recipe no longer lists is deleted, so a variant can't be linking it.
        HashSet<int> keptIds = [.. recipe.New.Where(n => n.Id > 0).Select(n => n.Id)];
        List<int> removedIds = [.. existingOwned.Keys.Where(id => !keptIds.Contains(id))];
        if (removedIds.Count > 0)
        {
            await SubAssemblyRepository.EnsureNoneLinkedElsewhereAsync(
                dbContext, u => removedIds.Contains(u.SubAssemblyId) && u.ProductId != productId, cancellationToken);
        }

        // The usages go first: they reference the product's own sub-assemblies about to be deleted. One on the
        // Sub-Assemblies screen the recipe no longer lists stays there; one of its own goes, with its lines (Cascade).
        await dbContext.ProductSubAssemblyUsages
            .Where(u => u.ProductId == productId)
            .ExecuteDeleteAsync(cancellationToken);

        if (removedIds.Count > 0)
        {
            foreach (var id in removedIds)
            {
                dbContext.Entry(existingOwned[id]).State = EntityState.Detached;
            }

            await dbContext.SubAssemblies.Where(s => removedIds.Contains(s.Id)).ExecuteDeleteAsync(cancellationToken);
        }

        // Its own ones kept take their role, and go to the Sub-Assemblies screen when they move out of a product-owned
        // role into one that isn't. One unlinked into a role that isn't product-owned was never the role's, so it stays
        // the product's own wherever it moves. One given another role or name is named after it again.
        List<(SubAssembly SubAssembly, string Name)> renames = [];
        foreach (var section in recipe.New.Where(n => n.Id > 0))
        {
            var stored = existingOwned[section.Id];
            var role = roles[section.RoleId];
            var sectionName = SubAssemblyRules.StoredSectionName(section.SectionName, role.Name);
            if (stored.RoleId != section.RoleId || !string.Equals(stored.SectionName, sectionName, StringComparison.Ordinal))
            {
                renames.Add((stored, SubAssemblyRules.StandaloneNameFor(productName, role.Name, sectionName)));
            }

            // Read before RoleId changes: the tracked Role isn't moved over to the new one until SaveChanges. One moved to
            // the Sub-Assemblies screen (MovesToSubAssemblies, or to In-House) goes there whatever its role, keeping its name, and is linked below.
            var wasRoleProductOwned = stored.Role!.IsProductOwned;
            stored.RoleId = section.RoleId;
            stored.OwnerProductId = !section.MovesToSubAssemblies && (role.IsProductOwned || !wasRoleProductOwned) ? productId : null;

            // Its section name is its product's; on the Sub-Assemblies screen it goes by its name.
            stored.SectionName = stored.OwnerProductId is null ? null : sectionName;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await SubAssemblyRepository.RenameAsync(dbContext, renames, cancellationToken);

        // New ones: the product's own in a product-owned role or when unlinked (ProductsOwn), otherwise, or when moved there,
        // kept on the Sub-Assemblies screen. Saved one at a time for the id its lines are written against, and named apart from every
        // other, those saved just before it included. The ones kept are relined, and every one is used at the product's
        // piece size.
        List<string> takenNames = recipe.New.Any(n => n.Id == 0) ? await dbContext.SubAssemblies.Select(s => s.Name).ToListAsync(cancellationToken) : [];
        Dictionary<int, int> subAssemblyIdOf = recipe.Linked.ToDictionary(l => l.SubAssemblyId, l => l.SubAssemblyId);
        List<(IReadOnlyList<SectionLineDraft> SectionLines, ProductSubAssemblyUsage Usage)> usages = [];
        foreach (var (section, index) in recipe.New.Select((n, i) => (n, i)))
        {
            SubAssembly subAssembly;
            if (section.Id > 0)
            {
                subAssembly = existingOwned[section.Id];
            }
            else
            {
                var role = roles[section.RoleId];
                var name = SubAssemblyRules.UniqueStandaloneName(SubAssemblyRules.StandaloneNameFor(productName, role.Name, section.SectionName), takenNames);
                takenNames.Add(name);
                var isOwn = section.Placement switch
                {
                    SectionPlacement.ByRole => role.IsProductOwned,
                    SectionPlacement.ProductsOwn => true,
                    SectionPlacement.MoveToSubAssemblies or SectionPlacement.MoveToInHouse => false,
                };
                subAssembly = new SubAssembly
                {
                    Name = name,
                    RoleId = section.RoleId,
                    OwnerProductId = isOwn ? productId : null,
                    SectionName = isOwn ? SubAssemblyRules.StoredSectionName(section.SectionName, role.Name) : null,
                };
                dbContext.SubAssemblies.Add(subAssembly);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            await SubAssemblyLineRepository.SetLinesAsync(dbContext, subAssembly, section.Lines, cancellationToken);

            // Moved to In-House: a made ingredient made from it, now that it's on the Sub-Assemblies screen with its lines.
            if (section.Placement is SectionPlacement.MoveToInHouse(var made))
            {
                await RawMaterialRepository.AddMadeAsync(dbContext, made, subAssembly.Id, cancellationToken);
            }

            var usage = new ProductSubAssemblyUsage
            {
                ProductId = productId,
                SubAssemblyId = subAssembly.Id,
                AuthoredField = section.AuthoredField,
                AuthoredValue = section.AuthoredValue,
                IsUnlocked = section.IsUnlocked,
                SortOrder = section.SortOrder,
            };
            dbContext.ProductSubAssemblyUsages.Add(usage);
            subAssemblyIdOf[RecipeDraft.SectionIdOf(section.Id, index)] = subAssembly.Id;
            usages.Add((section.SectionLines, usage));
        }

        // A linked one whose lines were changed in this recipe is relined where it's kept, before its add-ins are checked
        // against them; every product linking it follows, their costs read from its new totals.
        foreach (var link in recipe.Linked)
        {
            if (link.Lines is { } lines)
            {
                var linked = await dbContext.SubAssemblies.FirstAsync(s => s.Id == link.SubAssemblyId, cancellationToken);
                await SubAssemblyLineRepository.SetLinesAsync(dbContext, linked, lines, cancellationToken);
            }
        }

        // The linked usages go in together, then one save gives every one of them the id its add-ins need.
        List<(LinkedUsageDraft Draft, ProductSubAssemblyUsage Usage)> linkedUsages =
        [
            .. recipe.Linked.Select(l => (l, new ProductSubAssemblyUsage
            {
                ProductId = productId,
                SubAssemblyId = l.SubAssemblyId,
                AuthoredField = l.AuthoredField,
                AuthoredValue = l.AuthoredValue,
                IsUnlocked = l.IsUnlocked,
                SortOrder = l.SortOrder,
            })),
        ];

        dbContext.ProductSubAssemblyUsages.AddRange(linkedUsages.Select(p => p.Usage));
        await dbContext.SaveChangesAsync(cancellationToken);

        // Every section has its sub-assembly and its usage its id now, so a line that's another section can say which (by its
        // id, a new one's stand-in in the draft), written by the save below.
        dbContext.UsageSectionLines.AddRange(
            usages.Concat(linkedUsages.Select(p => (p.Draft.SectionLines, p.Usage)))
                .SelectMany(p => p.SectionLines.Select(l => new UsageSectionLine
                {
                    UsageId = p.Usage.Id,
                    SectionSubAssemblyId = subAssemblyIdOf[l.SectionId],
                    Grams = l.Grams,
                    AuthoredBakersPercent = l.AuthoredBakersPercent,
                    Position = l.Position,
                })));

        // This product's own extra ingredients on top of a linked recipe. They belong to the usage, not to
        // the sub-assembly, so two products linking the same one each keep their own.
        foreach (var (draft, usage) in linkedUsages.Where(p => p.Draft.AddIns.Count > 0))
        {
            await UsageAddInLineRepository.SetLinesAsync(
                dbContext, usage, linkedSubAssemblies[usage.SubAssemblyId].Name, draft.AddIns, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The products with a section in role <paramref name="roleId"/> on another of their sections' lines (UsageSectionLine),
    /// by name: while there are any, the role goes on going into other sections (SubAssemblyRoleRepository.UpdateAsync).
    /// Optionally only through <paramref name="subAssemblyId"/>, which keeps a role that can while it's on one
    /// (SubAssemblyRepository). A deleted product counts, named as deleted (ProductRules.ListedName).
    /// </summary>
    internal static async Task<IReadOnlyList<string>> ProductsWithSectionLinesInRoleAsync(
        TinapayanRMSDbContext dbContext, int roleId, int? subAssemblyId, CancellationToken cancellationToken) =>
        [
            .. (await dbContext.UsageSectionLines
                .Where(l => (subAssemblyId == null || l.SectionSubAssemblyId == subAssemblyId)
                    && dbContext.SubAssemblies.Any(s => s.Id == l.SectionSubAssemblyId && s.RoleId == roleId))
                .Select(l => new { l.Usage!.Product!.Name, l.Usage.Product.DeletedAt })
                .Distinct()
                .OrderBy(p => p.Name)
                .ToListAsync(cancellationToken))
                .Select(p => ProductRules.ListedName(p.Name, p.DeletedAt is not null)),
        ];
}
