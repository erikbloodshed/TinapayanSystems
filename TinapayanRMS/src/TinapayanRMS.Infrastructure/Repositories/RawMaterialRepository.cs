using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class RawMaterialRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IRawMaterialRepository
{
    public Task<IReadOnlyList<RawMaterial>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(
            dbContext => RawMaterialReads.GetWithDetailsAsync(dbContext, "ORDER BY m.name", null, cancellationToken), cancellationToken);

    public async Task<RawMaterial?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        (await dbContextFactory.ReadAsync(
            dbContext => RawMaterialReads.GetWithDetailsAsync(dbContext, "WHERE m.id = @id", new { id }, cancellationToken), cancellationToken))
        .SingleOrDefault();

    public async Task<IReadOnlyList<LinkingProduct>> GetDependentsAsync(int id, CancellationToken cancellationToken) =>
        [
            .. (await dbContextFactory.QueryAsync<DependentRow>(DependentsSql, new { id }, cancellationToken))
                .Select(p => new LinkingProduct(p.Id, ProductRules.ListedName(p.Name, p.DeletedAt is not null), p.CategoryName, p.IsComposite))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
        ];

    /// <summary>A product GetDependentsAsync finds. One in the Deleted folder still holds the material, and is named as deleted.</summary>
    private sealed record DependentRow(int Id, string Name, string? CategoryName, DateTime? DeletedAt, bool IsComposite);

    /// <summary>
    /// GetDependentsAsync's products. feeds is the material and every ingredient whose cost it feeds: a made one with it in its
    /// BOM (a line of the sub-assembly it's made from, or one of its add-ins: IngredientBoms), a linked one cut from it, and on up (both kinds are rejected when they'd close a loop). PostgreSQL lets a
    /// recursive query name itself only once in its recursive part, so feeds follows both kinds of link through one union
    /// of them. A recipe takes an
    /// ingredient through a sub-assembly's lines or a usage's add-ins, and a composite through the products it holds, and
    /// on up (a composite can't end up containing itself). Packaging is read as a product sees it: its own lines unless
    /// its packaging links, a set's lines when it links a set, and another product's packaging when it links that
    /// product, followed down the chain (PackagingLineRepository.ResolveEffectiveAsync). A composite's products bring
    /// their packaging only when it includes theirs (products.includes_component_packaging), and then all of it, so
    /// packaging_costs climbs from every product whose packaging cost the material is in to each composite like that
    /// holding it, and on up. A packaging link takes only the lines, so packaging_users doesn't climb through composites.
    /// A bulk packaging's lines, its own or a set's it links, are in its product's packaging cost too (bulk_users), but no
    /// link reads them, so nothing climbs from them but through composites.
    /// feeds, recipe_users and packaging_costs each stop where a row comes round again (CYCLE): the app refuses a loop, but
    /// one left by an edit outside it would run until the command timed out after 30 seconds. A UNION would end it too, but PostgreSQL sizes a UNION's hash table from its row estimate, here thousands
    /// of times too high, and that made this read about 20 ms slower. packaging_users can't meet a loop: it climbs from
    /// products that link no other product, and a product links one at most, so one in a loop links only inside it.
    /// </summary>
    private const string DependentsSql = """
        WITH RECURSIVE feeds AS (
            SELECT @id AS id
            UNION ALL
            SELECT e.id
            FROM feeds f
            JOIN (
                SELECT l.ingredient_id AS source_id, m.id FROM raw_materials m JOIN sub_assembly_lines l ON l.sub_assembly_id = m.sub_assembly_id
                UNION ALL
                SELECT a.add_in_ingredient_id, a.ingredient_id FROM ingredient_add_in_lines a
                UNION ALL
                SELECT m.linked_to_id, m.id FROM raw_materials m WHERE m.linked_to_id IS NOT NULL
            ) e ON e.source_id = f.id
        ) CYCLE id SET is_cycle USING path,
        section_users AS (
            SELECT u.product_id
            FROM product_sub_assembly_usages u
            JOIN sub_assembly_lines l ON l.sub_assembly_id = u.sub_assembly_id
            WHERE l.ingredient_id IN (SELECT id FROM feeds)
            UNION
            SELECT u.product_id
            FROM product_sub_assembly_usages u
            JOIN usage_add_in_lines a ON a.usage_id = u.id
            WHERE a.ingredient_id IN (SELECT id FROM feeds)
        ),
        recipe_users AS (
            SELECT product_id FROM section_users
            UNION ALL
            SELECT c.product_id FROM product_components c JOIN recipe_users r ON r.product_id = c.component_product_id
        ) CYCLE product_id SET is_cycle USING path,
        packaging_users AS (
            SELECT l.product_id
            FROM packaging_lines l
            WHERE l.packaging_material_id = @id AND NOT l.is_bulk
                AND NOT EXISTS (SELECT 1 FROM packaging_links k WHERE k.product_id = l.product_id AND NOT k.is_bulk)
            UNION ALL
            SELECT k.product_id
            FROM packaging_links k
            WHERE NOT k.is_bulk
                AND EXISTS (SELECT 1 FROM sub_assembly_packaging_lines s WHERE s.sub_assembly_id = k.linked_sub_assembly_id AND s.packaging_material_id = @id)
            UNION ALL
            SELECT k.product_id FROM packaging_links k JOIN packaging_users p ON p.product_id = k.linked_product_id
        ),
        bulk_users AS (
            SELECT l.product_id
            FROM packaging_lines l
            WHERE l.packaging_material_id = @id AND l.is_bulk
                AND NOT EXISTS (SELECT 1 FROM packaging_links k WHERE k.product_id = l.product_id AND k.is_bulk)
            UNION ALL
            SELECT k.product_id
            FROM packaging_links k
            WHERE k.is_bulk
                AND EXISTS (SELECT 1 FROM sub_assembly_packaging_lines s WHERE s.sub_assembly_id = k.linked_sub_assembly_id AND s.packaging_material_id = @id)
        ),
        packaging_costs AS (
            SELECT product_id FROM (SELECT product_id FROM packaging_users UNION ALL SELECT product_id FROM bulk_users) u
            UNION ALL
            SELECT c.product_id
            FROM product_components c
            JOIN packaging_costs p ON p.product_id = c.component_product_id
            JOIN products h ON h.id = c.product_id
            WHERE h.includes_component_packaging
        ) CYCLE product_id SET is_cycle USING path
        SELECT p.id, p.name, c.name AS category_name, p.deleted_at, p.is_composite
        FROM products p
        LEFT JOIN product_categories c ON c.id = p.category_id
        WHERE p.id IN (SELECT product_id FROM recipe_users) OR p.id IN (SELECT product_id FROM packaging_costs)
        """;

    public async Task AddAsync(RawMaterial material, CancellationToken cancellationToken)
    {
        // The material and its cascade commit together.
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await AddAsync(dbContext, material, cancellationToken))
        {
            await EnsureMadeIngredientFitsAsync(dbContext, material.Id, cancellationToken);
            await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, material.Id, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateAsync(RawMaterial material, CancellationToken cancellationToken)
    {
        // The material and its cascade commit together.
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await UpdateAsync(dbContext, material, cancellationToken))
        {
            await EnsureMadeIngredientFitsAsync(dbContext, material.Id, cancellationToken);
            await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, material.Id, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> ReapplyTargetBuffersAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return 0;
        }

        // The buffers and every cost they reach commit together.
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        List<int> idList = [.. ids.Distinct()];
        var materials = await dbContext.RawMaterials
            .Where(m => idList.Contains(m.Id) && m.Source == RawMaterialSource.Purchased && m.CostPerBaseUnit > 0m)
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);

        List<int> reapplied = [];
        foreach (var material in materials)
        {
            var target = RawMaterialRules.TargetBufferPercentOf(material);
            var bufferedCost = RawMaterialRules.StoredCost(RawMaterialRules.BufferedCost(material.CostPerBaseUnit, target));
            if (material.BufferedCostPerBaseUnit == bufferedCost && material.CostBufferPercent == target)
            {
                continue;
            }

            material.BufferedCostPerBaseUnit = bufferedCost;
            material.CostBufferPercent = target;
            material.UpdatedAt = dbContext.LocalNow();
            reapplied.Add(material.Id);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // A new buffer on an ingredient reaches the made and linked ingredients and sub-assemblies using it, as a Save's does;
        // a packaging material's needs nothing, since products cost their packaging lines on read.
        await IngredientCostPropagator.RecomputeAndPropagateAsync(
            dbContext, [.. materials.Where(m => reapplied.Contains(m.Id) && m.Type == RawMaterialType.Ingredient).Select(m => m.Id)], cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return reapplied.Count;
    }

    /// <summary>A purchased material's preferred brand as it's saved (trimmed, null for the dearest); none for any other.</summary>
    private static string? StoredPreferredBrand(RawMaterialSource source, string? brand) =>
        source == RawMaterialSource.Purchased ? RawMaterialRules.NormalizeBrand(brand) : null;

    /// <summary>
    /// A material's target buffer as it's stored: for a purchased one, the target given, refused out of range, or else its
    /// buffer, so every purchased material has one; none for a made or linked one, which has no buffer of its own to type.
    /// </summary>
    private static decimal? StoredTarget(RawMaterialSource source, decimal? target, decimal costBufferPercent)
    {
        if (source != RawMaterialSource.Purchased)
        {
            return null;
        }

        var percent = target ?? costBufferPercent;
        RawMaterialRules.EnsureValidCostBuffer(percent);
        return percent;
    }

    public Task MoveAsync(IReadOnlyCollection<RawMaterialMove> moves, CancellationToken cancellationToken) =>
        MoveAsync(moves, [], cancellationToken);

    public async Task MoveAsync(IReadOnlyCollection<RawMaterialMove> moves, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        if (moves.Count == 0)
        {
            return;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // One turn for the check and the write, so no save lands between them.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var materialIds = moves.Select(m => m.RawMaterialId).Distinct().ToList();
        var materials = await dbContext.RawMaterials.Where(m => materialIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, cancellationToken);
        if (materialIds.Where(id => !materials.ContainsKey(id)).ToList() is [var missingId, ..])
        {
            throw new BusinessRuleException($"Raw material {missingId} does not exist.");
        }

        // Checked rather than left to the foreign key, whose refusal would read as a duplicate name: a move undone after
        // the category it came from was deleted.
        var categoryIds = moves.Select(m => m.CategoryId).Distinct().ToList();
        var categories = await dbContext.RawMaterialCategories
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        if (categories.Count < categoryIds.Count)
        {
            throw new BusinessRuleException("The category to move it to no longer exists.");
        }

        var now = dbContext.LocalNow();
        foreach (var move in moves)
        {
            var material = materials[move.RawMaterialId];
            var category = categories[move.CategoryId];
            SavedVersionRules.EnsureNotSavedSince(checks, material.Id, material.Name, material.UpdatedAt);
            RawMaterialRules.EnsureCategoryMatchesType(material.Type, material.Source, category.Type, category.Name);
            material.CategoryId = move.CategoryId;
            material.UpdatedAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task RenameAsync(int id, string name, CancellationToken cancellationToken) =>
        RenameAsync(id, name, [], cancellationToken);

    public async Task RenameAsync(int id, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // One turn for the check and the write, so no save lands between them.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var existing = await dbContext.RawMaterials.FirstOrDefaultAsync(m => m.Id == id, cancellationToken)
            ?? throw new BusinessRuleException($"Raw material {id} does not exist.");
        SavedVersionRules.EnsureNotSavedSince(checks, id, existing.Name, existing.UpdatedAt);

        existing.Name = RawMaterialRules.StoredName(name);
        existing.UpdatedAt = dbContext.LocalNow();
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(
        RawMaterial material,
        IReadOnlyList<RawMaterialUnit> units,
        IReadOnlyList<(string? Brand, int? UnitOfMeasureId, decimal Price)>? brandPrices,
        IReadOnlyList<(int IngredientId, decimal Grams)>? addIns,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // One transaction for every part and the cost cascade they cause, so a part that's rejected,
        // or a cascade that fails, leaves nothing half-saved. Each step saves as it goes, so the checks
        // of the steps after it see what it wrote. The cascade runs once, after the last step.
        int id;
        var costChanged = false;
        await using (var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken))
        {
            // A copy of the form's fields: the caller's entity is never attached, and never given an
            // id by a save that then rolls back.
            var fields = new RawMaterial
            {
                Id = material.Id,
                Name = material.Name,
                Type = material.Type,
                CategoryId = material.CategoryId,
                Source = material.Source,
                WeightLossPercent = material.WeightLossPercent,
                Allergens = material.Allergens,
                TolerancePercent = material.TolerancePercent,
                SubAssemblyId = material.SubAssemblyId,
                LinkedToId = material.LinkedToId,
                WeightSharePercent = material.WeightSharePercent,
                CostSharePercent = material.CostSharePercent,
                BaseUnitId = material.BaseUnitId,
                CostBufferPercent = material.CostBufferPercent,
                TargetCostBufferPercent = material.TargetCostBufferPercent,
                PreferredBrand = material.PreferredBrand,
                BufferedCostPerBaseUnit = material.BufferedCostPerBaseUnit,

                // When the material the form opened had last been saved, for UpdateAsync's check (SavedVersionRules).
                UpdatedAt = material.UpdatedAt,
            };

            if (fields.Id == 0)
            {
                costChanged = await AddAsync(dbContext, fields, cancellationToken);
            }
            else
            {
                costChanged = await UpdateAsync(dbContext, fields, cancellationToken);
            }

            id = fields.Id;

            // The cost the brand prices are compared against, whatever the steps below do to it on the
            // way, so a Save logs at most one price, and only when it leaves the cost changed.
            var costBefore = await dbContext.RawMaterials.Where(m => m.Id == id).Select(m => m.CostPerBaseUnit).SingleAsync(cancellationToken);

            // The old brand prices go before the units do, so a unit only they were in can be removed.
            if (brandPrices is not null)
            {
                await RawMaterialBrandPriceRepository.RemoveAllAsync(dbContext, id, cancellationToken);
            }

            costChanged |= await SaveUnitsAsync(dbContext, id, units, cancellationToken);

            if (brandPrices is not null)
            {
                // Each price's unit is named by its unit of measure, since a unit added in this Save had no id: the
                // material's units are read once for all of them, now that they're saved.
                var unitIds = brandPrices.Any(p => p.UnitOfMeasureId is not null)
                    ? await dbContext.RawMaterialUnits.Where(u => u.RawMaterialId == id).ToDictionaryAsync(u => u.UnitOfMeasureId, u => u.Id, cancellationToken)
                    : [];
                List<RawMaterialBrandPrice> rows =
                [
                    .. brandPrices.Select(p => new RawMaterialBrandPrice { Brand = p.Brand, UnitId = UnitIdOf(unitIds, p.UnitOfMeasureId), Price = p.Price }),
                ];

                // Tracked already, by the add or update above: Find reads it again only if it isn't.
                var saved = await dbContext.RawMaterials.FindAsync([id], cancellationToken)
                    ?? throw new BusinessRuleException($"Raw material {id} does not exist.");

                // No buffered cost sent: it's worked out from the new prices, not the old ones UpdateAsync had.
                if (fields.Source == RawMaterialSource.Purchased && material.BufferedCostPerBaseUnit == 0m)
                {
                    saved.BufferedCostPerBaseUnit = 0m;
                }

                await RawMaterialBrandPriceRepository.AddAllAsync(dbContext, saved, rows, cancellationToken);
                costChanged |= await RawMaterialBrandPriceRepository.RepriceAsync(dbContext, saved, costBefore, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            if (addIns is not null)
            {
                await SetAddInsAsync(dbContext, id, addIns, cancellationToken);
                costChanged = true;
            }

            if (fields.Source == RawMaterialSource.Made)
            {
                await EnsureMadeIngredientFitsAsync(dbContext, id, cancellationToken);
            }

            if (costChanged)
            {
                await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, id, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await dbContext.RawMaterials.Where(m => m.Id == id).Select(m => m.Name).FirstOrDefaultAsync(cancellationToken) is not { } name)
        {
            return;
        }

        // Checked rather than left to the foreign keys, whose refusal reads only "in use elsewhere", so the message can name
        // what uses it, as deleting a product names what leans on it. Its units, brand prices, price history,
        // Price Simulator lines and a made one's own add-ins go with it (Cascade).
        static string Listed(string name, DateTime? deletedAt) => ProductRules.ListedName(name, deletedAt is not null);
        List<(string User, string How)> uses =
        [
            .. (await dbContext.SubAssemblyLines.Where(l => l.IngredientId == id).Select(l => l.SubAssembly!.Name).Distinct().ToListAsync(cancellationToken))
                .Select(n => (n, "recipe")),
            .. (await dbContext.SubAssemblyPackagingLines.Where(l => l.PackagingMaterialId == id).Select(l => l.SubAssembly!.Name).Distinct().ToListAsync(cancellationToken))
                .Select(n => (n, "packaging set")),
            .. (await dbContext.PackagingLines.Where(l => l.PackagingMaterialId == id).Select(l => new { l.Product!.Name, l.Product.DeletedAt }).Distinct().ToListAsync(cancellationToken))
                .Select(p => (Listed(p.Name, p.DeletedAt), "packaging")),
            .. (await dbContext.UsageAddInLines.Where(l => l.IngredientId == id).Select(l => new { l.Usage!.Product!.Name, l.Usage.Product.DeletedAt }).Distinct().ToListAsync(cancellationToken))
                .Select(p => (Listed(p.Name, p.DeletedAt), "add-in")),
            .. (await dbContext.IngredientAddInLines.Where(l => l.AddInIngredientId == id).Select(l => l.Ingredient!.Name).Distinct().ToListAsync(cancellationToken))
                .Select(n => (n, "add-in")),
            .. (await dbContext.RawMaterials.Where(m => m.LinkedToId == id).Select(m => m.Name).ToListAsync(cancellationToken))
                .Select(n => (n, "linked to it")),
        ];
        RawMaterialRules.EnsureNotInUse(name, uses);

        await dbContext.RawMaterials.Where(m => m.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Adds <paramref name="material"/> and saves it, rejecting fields that don't fit its type or source, or a
    /// link that doesn't fit. A linked ingredient takes the buffer of the one it's linked to, whatever it was
    /// given, and a made one is always stored at 0 (RawMaterialRules.StoredCostBufferPercent). A new material has
    /// no cost yet, so its buffered cost only stands if one was typed for a purchased
    /// material; otherwise its first brand price or the cascade works it out. Returns whether the caller must
    /// cascade its cost: a linked ingredient's is worked out from the one it's linked to, and a made one's from the
    /// sub-assembly it's made from, which the caller checks first (EnsureMadeIngredientFitsAsync).
    /// </summary>
    internal static async Task<bool> AddAsync(TinapayanRMSDbContext dbContext, RawMaterial material, CancellationToken cancellationToken)
    {
        material.Name = RawMaterialRules.StoredName(material.Name);
        RawMaterialRules.EnsureFieldsMatchType(material);
        RawMaterialRules.EnsureFieldsMatchSource(material);
        RawMaterialRules.EnsureValidCostBuffer(material.CostBufferPercent);
        RawMaterialRules.EnsureValidBufferedCost(material.BufferedCostPerBaseUnit);
        await EnsureCategoryMatchesAsync(dbContext, material, cancellationToken);
        var inheritedBuffer = await EnsureValidLinkAsync(dbContext, material, cancellationToken);
        material.CostBufferPercent = RawMaterialRules.StoredCostBufferPercent(material.Source, inheritedBuffer, material.CostBufferPercent);
        material.TargetCostBufferPercent = StoredTarget(material.Source, material.TargetCostBufferPercent, material.CostBufferPercent);
        material.PreferredBrand = StoredPreferredBrand(material.Source, material.PreferredBrand);

        material.BufferedCostPerBaseUnit = material.Source == RawMaterialSource.Purchased
            ? RawMaterialRules.StoredCost(material.BufferedCostPerBaseUnit)
            : 0m;

        material.UpdatedAt = dbContext.LocalNow();
        dbContext.RawMaterials.Add(material);
        await dbContext.SaveChangesAsync(cancellationToken);

        return material.Source != RawMaterialSource.Purchased;
    }

    /// <summary>
    /// Move to In-House, from a product's section or from the Sub-Assemblies screen: a new made ingredient
    /// (<paramref name="made"/>) made from <paramref name="subAssemblyId"/>, with no add-ins and the draft's weight loss
    /// (EnsureFieldsMatchSource refuses one out of range), costed (with nothing using it yet, the cascade stops there), on the caller's
    /// context and in its transaction. Returns its id. The caller checks the name
    /// (SubAssemblyRules.EnsureValidMadeIngredientName); a category that isn't Made, and a sub-assembly a made ingredient
    /// can't be made from, are refused here.
    /// </summary>
    internal static async Task<int> AddMadeAsync(
        TinapayanRMSDbContext dbContext, MadeIngredientDraft made, int subAssemblyId, CancellationToken cancellationToken)
    {
        var ingredient = new RawMaterial
        {
            Name = made.Name.Trim(),
            Type = RawMaterialType.Ingredient,
            Source = RawMaterialSource.Made,
            WeightLossPercent = made.WeightLossPercent,
            SubAssemblyId = subAssemblyId,
            CategoryId = made.CategoryId,
        };
        await AddAsync(dbContext, ingredient, cancellationToken);
        await EnsureMadeIngredientFitsAsync(dbContext, ingredient.Id, cancellationToken);
        await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, ingredient.Id, cancellationToken);
        return ingredient.Id;
    }

    /// <summary>
    /// Replaces a made ingredient's add-ins with <paramref name="addIns"/>, in their order, and saves, once every one
    /// passes: an ingredient, positive grams, each once, and none its sub-assembly already has. Its cost is the caller's
    /// to cascade, in its transaction.
    /// </summary>
    private static async Task SetAddInsAsync(
        TinapayanRMSDbContext dbContext, int ingredientId, IReadOnlyList<(int IngredientId, decimal Grams)> addIns, CancellationToken cancellationToken)
    {
        var made = await MadeIngredientRecipeAsync(dbContext, ingredientId, cancellationToken);

        var names = await LineChecks.UsableIngredientNamesAsync(dbContext, [.. addIns.Select(a => a.IngredientId)], cancellationToken);
        IngredientBomRules.EnsureValidAddIns(
            [.. addIns.Select(a => (a.IngredientId, a.Grams, names[a.IngredientId]))], made.SubAssemblyName, made.LineIngredientIds);

        await dbContext.IngredientAddInLines.Where(l => l.IngredientId == ingredientId).ExecuteDeleteAsync(cancellationToken);
        dbContext.IngredientAddInLines.AddRange(addIns.Select((a, index) => new IngredientAddInLine
        {
            IngredientId = ingredientId,
            AddInIngredientId = a.IngredientId,
            Grams = a.Grams,
            SortOrder = index,
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Refuses a made ingredient, as saved on <paramref name="dbContext"/>, that doesn't fit what it's made from: a
    /// sub-assembly that's a packaging set or a product's own, an add-in its recipe now has, or a recipe with the made
    /// ingredient in it, directly or through another one. Nothing to check for any other material. Call after every part
    /// of a save is written, before its cascade: a save that changes the sub-assembly and the add-ins together is checked as
    /// a whole.
    /// </summary>
    private static async Task EnsureMadeIngredientFitsAsync(TinapayanRMSDbContext dbContext, int id, CancellationToken cancellationToken)
    {
        if (!await dbContext.RawMaterials.AnyAsync(m => m.Id == id && m.Source == RawMaterialSource.Made, cancellationToken))
        {
            return;
        }

        var made = await MadeIngredientRecipeAsync(dbContext, id, cancellationToken);
        SubAssemblyRules.EnsureLinkableByMadeIngredient(made.SubAssemblyName, made.OwnerName, made.IsPackaging);

        var addIns = await dbContext.IngredientAddInLines
            .Where(l => l.IngredientId == id)
            .OrderBy(l => l.SortOrder)
            .Select(l => new { l.AddInIngredientId, l.Grams, l.AddInIngredient!.Name })
            .ToListAsync(cancellationToken);
        IngredientBomRules.EnsureValidAddIns([.. addIns.Select(a => (a.AddInIngredientId, a.Grams, a.Name))], made.SubAssemblyName, made.LineIngredientIds);

        IngredientBomRules.EnsureNotInOwnRecipe(id, made.Name, made.SubAssemblyName, made.LineIngredientIds);
        await IngredientDependencies.EnsureNoCycleAsync(dbContext, [id], cancellationToken);
    }

    /// <summary>A made ingredient's name, and the sub-assembly it's made from: its name, owner, kind and lines' ingredients.</summary>
    private sealed record MadeIngredientRecipe(string Name, string SubAssemblyName, string? OwnerName, bool IsPackaging, IReadOnlyCollection<int> LineIngredientIds);

    private static async Task<MadeIngredientRecipe> MadeIngredientRecipeAsync(TinapayanRMSDbContext dbContext, int id, CancellationToken cancellationToken)
    {
        var made = await dbContext.RawMaterials
            .Where(m => m.Id == id)
            .Select(m => new { m.Name, m.Source, m.SubAssemblyId })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Ingredient {id} does not exist.");
        if (made is not { Source: RawMaterialSource.Made, SubAssemblyId: { } subAssemblyId })
        {
            throw new BusinessRuleException("Only a made ingredient has add-ins.");
        }

        var subAssembly = await dbContext.SubAssemblies
            .Where(s => s.Id == subAssemblyId)
            .Select(s => new { s.Name, OwnerName = s.OwnerProduct!.Name, s.Role!.IsPackaging })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException("The sub-assembly it's made from no longer exists.");
        var lineIngredientIds = await dbContext.SubAssemblyLines
            .Where(l => l.SubAssemblyId == subAssemblyId)
            .Select(l => l.IngredientId)
            .ToListAsync(cancellationToken);

        return new MadeIngredientRecipe(made.Name, subAssembly.Name, subAssembly.OwnerName, subAssembly.IsPackaging, lineIngredientIds);
    }

    /// <summary>A material goes in a category of its own type, a made ingredient in a Made one. A category that doesn't exist is left to the foreign key.</summary>
    private static async Task EnsureCategoryMatchesAsync(TinapayanRMSDbContext dbContext, RawMaterial material, CancellationToken cancellationToken)
    {
        var category = await dbContext.RawMaterialCategories
            .Where(c => c.Id == material.CategoryId)
            .Select(c => new { c.Name, c.Type })
            .FirstOrDefaultAsync(cancellationToken);
        if (category is not null)
        {
            RawMaterialRules.EnsureCategoryMatchesType(material.Type, material.Source, category.Type, category.Name);
        }
    }

    /// <summary>
    /// Copies the form's fields onto the stored material and saves it. Returns whether the caller must
    /// cascade its cost: a made ingredient's weight loss percent or sub-assembly, a linked ingredient's link or shares,
    /// or an ingredient's buffer or fixed buffered cost may have just changed.
    /// </summary>
    internal static async Task<bool> UpdateAsync(TinapayanRMSDbContext dbContext, RawMaterial material, CancellationToken cancellationToken)
    {
        RawMaterialRules.EnsureFieldsMatchType(material);
        RawMaterialRules.EnsureFieldsMatchSource(material);
        RawMaterialRules.EnsureValidCostBuffer(material.CostBufferPercent);
        RawMaterialRules.EnsureValidBufferedCost(material.BufferedCostPerBaseUnit);

        var existing = await dbContext.RawMaterials.FirstOrDefaultAsync(m => m.Id == material.Id, cancellationToken)
            ?? throw new BusinessRuleException($"Raw material {material.Id} does not exist.");

        // Not over a save made since the form opened it, by another PC: material.UpdatedAt is the time it opened, if it says.
        SavedVersionRules.EnsureNotSavedSince(existing.Name, existing.UpdatedAt, material.UpdatedAt);

        RawMaterialRules.EnsureTypeUnchanged(existing.Type, material.Type);
        RawMaterialRules.EnsureSourceUnchanged(existing.Source, material.Source);
        await EnsureCategoryMatchesAsync(dbContext, material, cancellationToken);
        var inheritedBuffer = await EnsureValidLinkAsync(dbContext, material, cancellationToken);

        // Only a packaging material can get here: an ingredient's is always null (EnsureFieldsMatchType).
        if (existing.BaseUnitId != material.BaseUnitId)
        {
            RawMaterialRules.EnsureBaseUnitCanChange(
                hasUnits: await dbContext.RawMaterialUnits.AnyAsync(u => u.RawMaterialId == existing.Id, cancellationToken),
                hasPrices: await dbContext.RawMaterialBrandPrices.AnyAsync(p => p.RawMaterialId == existing.Id, cancellationToken)
                    || await dbContext.RawMaterialPriceHistories.AnyAsync(h => h.RawMaterialId == existing.Id, cancellationToken),
                hasLines: await dbContext.PackagingLines.AnyAsync(l => l.PackagingMaterialId == existing.Id, cancellationToken)
                    || await dbContext.SubAssemblyPackagingLines.AnyAsync(l => l.PackagingMaterialId == existing.Id, cancellationToken));
        }

        // Field by field, not a blind Update(): CostPerBaseUnit and BufferedCostPerBaseUnit are owned
        // by the price-history and BOM rollups, and the units by RawMaterialUnitRepository, not by this form.
        existing.Name = RawMaterialRules.StoredName(material.Name);
        existing.CategoryId = material.CategoryId;
        existing.WeightLossPercent = material.WeightLossPercent;
        existing.Allergens = material.Allergens;
        existing.TolerancePercent = material.TolerancePercent;
        existing.SubAssemblyId = material.SubAssemblyId;
        existing.LinkedToId = material.LinkedToId;
        existing.WeightSharePercent = material.WeightSharePercent;
        existing.CostSharePercent = material.CostSharePercent;
        existing.BaseUnitId = material.BaseUnitId;
        // The form saved it; its cost has its own date, stamped by the DbContext only when a cost really moves.
        existing.UpdatedAt = dbContext.LocalNow();

        // A purchased material's buffered cost is the fixed amount the form sends, which the buffer percent
        // doesn't move (typing the percent on the screen works the amount out). A made one's is a BOM rollup of
        // its components' buffered costs, which the cascade redoes, and it adds no buffer of its own, so its
        // percent is stored as 0. A linked one's buffer is the linked-to ingredient's, not the form's.
        var costBufferPercent = RawMaterialRules.StoredCostBufferPercent(existing.Source, inheritedBuffer, material.CostBufferPercent);
        // Either one reaches what's linked to it: its parts copy its buffer percent, and cut from its buffered cost.
        var bufferChanged = existing.CostBufferPercent != costBufferPercent;
        existing.CostBufferPercent = costBufferPercent;
        existing.TargetCostBufferPercent = StoredTarget(
            existing.Source, material.TargetCostBufferPercent ?? existing.TargetCostBufferPercent, existing.CostBufferPercent);
        existing.PreferredBrand = StoredPreferredBrand(existing.Source, material.PreferredBrand);
        // None sent (0) is worked out afresh from the cost and the percent, as for a first price.
        // Stored to the column's places, so a buffered cost sent again unchanged compares equal and doesn't cascade.
        if (existing.Source == RawMaterialSource.Purchased)
        {
            var bufferedCost = RawMaterialRules.StoredCost(material.BufferedCostPerBaseUnit > 0
                ? material.BufferedCostPerBaseUnit
                : RawMaterialRules.BufferedCost(existing.CostPerBaseUnit, existing.CostBufferPercent));
            bufferChanged |= existing.BufferedCostPerBaseUnit != bufferedCost;
            existing.BufferedCostPerBaseUnit = bufferedCost;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // WeightLossPercent or the sub-assembly, or the link and its shares, may have just changed; the cascade
        // recomputes the cost from its current BOM or link. A new buffer on an ingredient reaches the made and linked
        // ingredients and sub-assemblies using it; a packaging material's needs nothing, since products
        // cost their packaging lines on read.
        return existing.Source is RawMaterialSource.Made or RawMaterialSource.Linked
            || (bufferChanged && existing.Type == RawMaterialType.Ingredient);
    }

    /// <summary>
    /// A linked ingredient's link must be to another ingredient, must leave room among that ingredient's other
    /// parts (together at most 100% of its weight and of its cost), and must not close a loop through BOMs
    /// and links. Nothing to check for any other source. Call after EnsureFieldsMatchSource. Returns the
    /// linked-to ingredient's cost buffer, which a linked ingredient inherits, or null when it isn't linked.
    /// </summary>
    private static async Task<decimal?> EnsureValidLinkAsync(TinapayanRMSDbContext dbContext, RawMaterial material, CancellationToken cancellationToken)
    {
        if (material is not { Source: RawMaterialSource.Linked, LinkedToId: { } linkedToId, WeightSharePercent: { } weightShare, CostSharePercent: { } costShare })
        {
            return null;
        }

        var linkedTo = await dbContext.RawMaterials
            .Where(m => m.Id == linkedToId)
            .Select(m => new { m.Name, m.Type, m.CostBufferPercent })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Ingredient {linkedToId} does not exist.");

        RawMaterialRules.EnsureValidLinkTarget(material.Id, linkedToId, linkedTo.Type, linkedTo.Name);

        var otherParts = await dbContext.RawMaterials
            .Where(m => m.LinkedToId == linkedToId && m.Id != material.Id)
            .OrderBy(m => m.Name)
            .Select(m => new { m.Name, m.WeightSharePercent, m.CostSharePercent })
            .ToListAsync(cancellationToken);

        RawMaterialRules.EnsureLinkSharesFit(
            material.Name,
            linkedTo.Name,
            weightShare,
            costShare,
            [.. otherParts.Select(p => (p.Name, p.WeightSharePercent ?? 0m, p.CostSharePercent ?? 0m))]);

        // A new ingredient has nothing depending on it yet, so it can't close a loop.
        if (material.Id != 0)
        {
            var graph = await IngredientDependencies.LoadAsync(dbContext, cancellationToken);
            graph.EnsureNoCycle(material.Id, [linkedToId], material.Name);
        }

        return linkedTo.CostBufferPercent;
    }

    /// <summary>
    /// Makes the material's alternative units match <paramref name="units"/>: removes the saved ones
    /// missing from it, then updates those with an id, then adds those without. Removing first lets a
    /// removed unit of measure come back as a new row. Returns whether a corrected multiplier changed an ingredient's cost.
    /// </summary>
    private static async Task<bool> SaveUnitsAsync(
        TinapayanRMSDbContext dbContext, int rawMaterialId, IReadOnlyList<RawMaterialUnit> units, CancellationToken cancellationToken)
    {
        var keptIds = units.Where(u => u.Id != 0).Select(u => u.Id).ToList();
        var removedIds = await dbContext.RawMaterialUnits
            .Where(u => u.RawMaterialId == rawMaterialId && !keptIds.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        foreach (var removedId in removedIds)
        {
            await RawMaterialUnitRepository.DeleteAsync(dbContext, removedId, cancellationToken);
        }

        var costChanged = false;
        foreach (var unit in units.Where(u => u.Id != 0))
        {
            costChanged |= await RawMaterialUnitRepository.UpdateAsync(dbContext, ForMaterial(unit, rawMaterialId), cancellationToken);
        }

        foreach (var unit in units.Where(u => u.Id == 0))
        {
            await RawMaterialUnitRepository.AddAsync(dbContext, ForMaterial(unit, rawMaterialId), cancellationToken);
        }

        return costChanged;

        // The caller's units are never changed: a new material's didn't know its id yet.
        static RawMaterialUnit ForMaterial(RawMaterialUnit unit, int rawMaterialId) => new()
        {
            Id = unit.Id,
            RawMaterialId = rawMaterialId,
            UnitOfMeasureId = unit.UnitOfMeasureId,
            BaseUnitsPerUnit = unit.BaseUnitsPerUnit,
            Description = unit.Description,
        };
    }

    /// <summary>
    /// The id of the material's unit in <paramref name="unitOfMeasureId"/>, or null for a price per base
    /// unit. A new price names its unit by unit of measure because a unit added in the same save had no
    /// id yet; a material has each unit of measure at most once.
    /// </summary>
    /// <summary>The material's own unit a price is in, by unit of measure; null for a price per base unit.</summary>
    private static int? UnitIdOf(Dictionary<int, int> unitIdsByUnitOfMeasure, int? unitOfMeasureId) =>
        unitOfMeasureId is not { } unitOfMeasure ? null
        : unitIdsByUnitOfMeasure.TryGetValue(unitOfMeasure, out var unitId) ? unitId
        : throw new BusinessRuleException("A price's unit must be one of that material's own units.");
}
