using Dapper;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class RawMaterialBrandPriceRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IRawMaterialBrandPriceRepository
{
    /// <summary>In the order they were added, each with its pack's and its contents' units of measure (if any).</summary>
    public Task<IReadOnlyList<RawMaterialBrandPrice>> GetForRawMaterialAsync(int rawMaterialId, CancellationToken cancellationToken) =>
        ReadAsync("WHERE p.raw_material_id = @rawMaterialId ORDER BY p.id", new { rawMaterialId }, cancellationToken);

    public Task<IReadOnlyList<RawMaterialBrandPrice>> GetAllAsync(CancellationToken cancellationToken) =>
        ReadAsync("ORDER BY p.raw_material_id, p.id", null, cancellationToken);

    /// <summary>Brand prices with their pack's and contents' units of measure, filtered and ordered by <paramref name="whereAndOrder"/>.</summary>
    private Task<IReadOnlyList<RawMaterialBrandPrice>> ReadAsync(string whereAndOrder, object? parameters, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<RawMaterialBrandPrice>>(
            async dbContext => (await dbContext.Connection().QueryAsync<RawMaterialBrandPrice, UnitOfMeasure?, UnitOfMeasure?, RawMaterialBrandPrice>(
                dbContext.Command(
                    $"""
                    SELECT {Columns.Of<RawMaterialBrandPrice>("p")}, {Columns.Of<UnitOfMeasure>("pu")}, {Columns.Of<UnitOfMeasure>("cu")}
                    FROM raw_material_brand_prices p
                    LEFT JOIN units_of_measure pu ON pu.id = p.pack_unit_id
                    LEFT JOIN units_of_measure cu ON cu.id = p.contents_unit_id
                    {whereAndOrder}
                    """,
                    parameters,
                    cancellationToken),
                (brandPrice, packUnit, contentsUnit) =>
                {
                    brandPrice.PackUnit = packUnit;
                    brandPrice.ContentsUnit = contentsUnit;
                    return brandPrice;
                },
                splitOn: "Id,Id")).AsList(),
            cancellationToken);

    public async Task SetAsync(int rawMaterialId, IReadOnlyList<RawMaterialBrandPrice> brandPrices, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // The prices, the cost they give and its cascade commit together.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var material = await dbContext.RawMaterials.FirstOrDefaultAsync(m => m.Id == rawMaterialId, cancellationToken)
            ?? throw new BusinessRuleException($"Raw material {rawMaterialId} does not exist.");
        var costBefore = material.CostPerBaseUnit;

        await RemoveAllAsync(dbContext, rawMaterialId, cancellationToken);
        await AddAllAsync(dbContext, material, brandPrices, cancellationToken);
        var costChanged = await RepriceAsync(dbContext, material, costBefore, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (costChanged)
        {
            await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, rawMaterialId, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AcceptPricesAsync(IReadOnlyList<AcceptedPrice> accepted, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // Every price, the costs they give and the cascade commit together.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var byId = accepted.ToDictionary(a => a.BrandPriceId);
        var rows = await dbContext.RawMaterialBrandPrices.Where(p => byId.Keys.Contains(p.Id)).ToListAsync(cancellationToken);
        if (rows.Count < byId.Count || rows.Any(r => r.Price != byId[r.Id].Before))
        {
            throw new BusinessRuleException("A price was changed since these were read from TinapayanMMS, on this screen or another PC. They've been read again: look them over, then accept.");
        }

        var materialIds = rows.Select(r => r.RawMaterialId).Distinct().ToList();
        var materials = await dbContext.RawMaterials.Where(m => materialIds.Contains(m.Id)).OrderBy(m => m.Id).ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            RawMaterialRules.EnsureValidBrandPrice(byId[row.Id].Price);
            row.Price = AtColumnScale(byId[row.Id].Price);
            row.MmsUnitSize = byId[row.Id].MmsUnitSize is { } size ? AtColumnScale(size) : row.MmsUnitSize;
            if (byId[row.Id].Contents is { } contents)
            {
                row.BaseUnitsPerPack = AtColumnScale(row.BaseUnitsPerPack * contents / row.ContentsQuantity);
                row.ContentsQuantity = AtColumnScale(contents);
            }
        }

        // A pack that holds another amount now may be one the material has a price for already.
        foreach (var id in rows.Where(r => byId[r.Id].Contents is not null).Select(r => r.RawMaterialId).Distinct())
        {
            await EnsureDistinctAsync(dbContext, await dbContext.RawMaterialBrandPrices.Where(p => p.RawMaterialId == id).ToListAsync(cancellationToken), cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var costsMoved = new List<int>();
        foreach (var material in materials)
        {
            if (await RepriceAsync(dbContext, material, material.CostPerBaseUnit, cancellationToken))
            {
                costsMoved.Add(material.Id);
            }

            // So a form another PC has open with the old price is refused, not saved over this one.
            material.UpdatedAt = dbContext.LocalNow();
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, costsMoved, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Removes every brand price of the material.</summary>
    internal static Task RemoveAllAsync(TinapayanRMSDbContext dbContext, int rawMaterialId, CancellationToken cancellationToken) =>
        dbContext.RawMaterialBrandPrices.Where(p => p.RawMaterialId == rawMaterialId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// <paramref name="entries"/> as the prices they save as, for <paramref name="material"/>: each pack's base units worked
    /// out from its contents (none for a price per base unit, which holds 1), a contents unit converting as
    /// StandardUnitRules has it for the material's type and base unit, so one that doesn't is refused.
    /// </summary>
    internal static async Task<IReadOnlyList<RawMaterialBrandPrice>> PricesOfAsync(
        TinapayanRMSDbContext dbContext, RawMaterial material, IReadOnlyList<BrandPriceEntry> entries, CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return [];
        }

        var unitsOfMeasure = await dbContext.UnitsOfMeasure.AsNoTracking().ToDictionaryAsync(u => u.Id, cancellationToken);
        var baseUnit = material.BaseUnitId is { } baseUnitId ? unitsOfMeasure.GetValueOrDefault(baseUnitId) : null;

        UnitOfMeasure? Find(int? id) =>
            id is not { } key ? null
            : unitsOfMeasure.TryGetValue(key, out var unit) ? unit
            : throw new BusinessRuleException("A price's unit isn't one of the units of measure.");

        return
        [
            .. entries.Select(e =>
            {
                var pack = Find(e.PackUnitOfMeasureId);
                var contentsUnit = pack is null ? null : Find(e.ContentsUnitOfMeasureId);
                var contentsQuantity = pack is null ? 1m : e.ContentsQuantity;
                var size = contentsUnit is null ? 1m : StandardUnitRules.BaseUnitsPerUnit(contentsUnit, material.Type, baseUnit);
                return new RawMaterialBrandPrice
                {
                    SupplierId = e.SupplierId,
                    Brand = e.Brand,
                    PackUnitId = pack?.Id,
                    ContentsQuantity = contentsQuantity,
                    ContentsUnitId = contentsUnit?.Id,
                    BaseUnitsPerPack = RawMaterialRules.BaseUnitsPerPack(contentsQuantity, size),
                    Price = e.Price,
                    MmsItemId = e.Mms?.ItemId,
                    MmsSupplierId = e.Mms?.SupplierId,
                    MmsName = e.Mms?.Name,
                    MmsUnit = e.Mms?.Unit,
                    MmsUnitSize = e.Mms?.UnitSize,
                    TakesMmsPrice = e.Mms?.TakesPrice == true,
                };
            }),
        ];
    }

    /// <summary>
    /// Refuses a supplier <paramref name="supplierIds"/> names that's no longer listed: one deleted in Settings → Suppliers
    /// after a form picked it, which nothing saved named yet, so its delete wasn't refused. Read only when a supplier is named.
    /// </summary>
    internal static async Task EnsureSuppliersListedAsync(
        TinapayanRMSDbContext dbContext, IEnumerable<int?> supplierIds, CancellationToken cancellationToken)
    {
        var ids = supplierIds.OfType<int>().Distinct().ToList();
        if (ids.Count > 0 && await dbContext.Suppliers.CountAsync(s => ids.Contains(s.Id), cancellationToken) < ids.Count)
        {
            throw new BusinessRuleException(
                "A supplier picked here, on a price or in Basis, has been deleted in Settings → Suppliers. Pick another, or leave it empty.");
        }
    }

    /// <summary>
    /// <paramref name="brandPrice"/> as it's stored on <paramref name="materialId"/>: a copy, so the caller's row is never
    /// attached, nor given an id by a save that then rolls back; one per base unit holding one; its figures at their columns'
    /// 4 places (as <see cref="RawMaterialRules.StoredCost"/> keeps a cost at its own).
    /// </summary>
    private static RawMaterialBrandPrice Stored(int materialId, RawMaterialBrandPrice brandPrice) => new()
    {
        RawMaterialId = materialId,
        SupplierId = brandPrice.SupplierId,
        Brand = RawMaterialRules.NormalizeBrand(brandPrice.Brand),
        PackUnitId = brandPrice.PackUnitId,
        BaseUnitsPerPack = brandPrice.PackUnitId is null ? 1m : AtColumnScale(brandPrice.BaseUnitsPerPack),
        ContentsQuantity = brandPrice.PackUnitId is null ? 1m : AtColumnScale(brandPrice.ContentsQuantity),
        ContentsUnitId = brandPrice.PackUnitId is null ? null : brandPrice.ContentsUnitId,
        Price = AtColumnScale(brandPrice.Price),
        MmsItemId = brandPrice.MmsItemId,
        MmsSupplierId = brandPrice.MmsSupplierId,
        MmsName = brandPrice.MmsName,
        MmsUnit = brandPrice.MmsUnit,
        MmsUnitSize = brandPrice.MmsUnitSize is { } size ? AtColumnScale(size) : null,
        TakesMmsPrice = brandPrice.TakesMmsPrice,
    };

    private static decimal AtColumnScale(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Adds <paramref name="brandPrices"/> to a purchased material that has none, and saves. Each must be positive, its pack
    /// hold more than 0, and a supplier's brand is priced once per pack.
    /// </summary>
    internal static async Task AddAllAsync(
        TinapayanRMSDbContext dbContext, RawMaterial material, IReadOnlyList<RawMaterialBrandPrice> brandPrices, CancellationToken cancellationToken)
    {
        if (brandPrices.Count == 0)
        {
            return;
        }

        if (material.Source != RawMaterialSource.Purchased)
        {
            throw new BusinessRuleException("Only a purchased material has purchase prices.");
        }

        // Each as it will be stored: a price per base unit holds one, and the figures are kept at their columns' 4 places, so
        // the checks below see what the check constraints and the next read will.
        var stored = brandPrices.Select(p => Stored(material.Id, p)).ToList();

        // The screen has checked them, naming the supplier; this is the backstop, which reads its name only to refuse.
        await EnsureDistinctAsync(dbContext, stored, cancellationToken);
        await EnsureMatchesAreItsOwnAsync(dbContext, material.Id, stored, cancellationToken);

        foreach (var (typed, brandPrice) in brandPrices.Zip(stored))
        {
            RawMaterialRules.EnsureValidBrandPrice(typed.Price);
            if (typed.PackUnitId is not null && (typed.BaseUnitsPerPack <= 0 || typed.ContentsQuantity <= 0))
            {
                throw new BusinessRuleException("A pack's contents must be more than 0.");
            }

            if (brandPrice.Price <= 0 || brandPrice.BaseUnitsPerPack <= 0 || brandPrice.ContentsQuantity <= 0)
            {
                throw new BusinessRuleException(
                    "A price or a pack's contents is too small to keep: prices and packs are kept to 4 decimal places, of a peso and of the material's base unit.");
            }

            dbContext.RawMaterialBrandPrices.Add(brandPrice);
        }
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Refuses a material's prices with a supplier's brand twice for one pack.</summary>
    private static async Task EnsureDistinctAsync(TinapayanRMSDbContext dbContext, IEnumerable<RawMaterialBrandPrice> prices, CancellationToken cancellationToken)
    {
        if (RawMaterialRules.FindDuplicateBrandPrice(prices.Select(p => (p.SupplierId, p.Brand, p.PackUnitId, p.BaseUnitsPerPack))) is { } duplicate)
        {
            var supplierName = duplicate.SupplierId is { } supplierId
                ? await dbContext.Suppliers.Where(s => s.Id == supplierId).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken)
                : null;
            throw RawMaterialRules.DuplicateBrandPrice(supplierName, duplicate.Brand);
        }
    }

    /// <summary>Refuses a match to an item of TinapayanMMS's that another raw material has (MmsPriceRules.TakenBy).</summary>
    private static async Task EnsureMatchesAreItsOwnAsync(
        TinapayanRMSDbContext dbContext, int materialId, List<RawMaterialBrandPrice> stored, CancellationToken cancellationToken)
    {
        var matches = stored.Select(MmsMatch.Of).OfType<MmsMatch>().ToList();
        if (matches.Count == 0)
        {
            return;
        }

        matches.ForEach(MmsPriceRules.EnsureValid);
        var ids = matches.Select(m => m.ItemId).Distinct().ToList();
        var taken = await dbContext.RawMaterialBrandPrices
            .Where(p => p.RawMaterialId != materialId && p.MmsItemId != null && ids.Contains(p.MmsItemId.Value))
            .Select(p => new { p.MmsItemId, p.RawMaterial!.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (taken is not null)
        {
            throw MmsPriceRules.TakenBy(matches.First(m => m.ItemId == taken.MmsItemId).Name, taken.Name);
        }
    }

    /// <summary>
    /// Reprices a purchased material from its saved brand prices (ApplyBrandPrices: its preferred brand's, else the
    /// dearest) without saving. When
    /// its cost is no longer <paramref name="costBefore"/>, the brand price it now comes from is logged in
    /// price history, dated today. Returns whether an ingredient's cost changed, which the caller cascades
    /// before its transaction commits; a packaging material's needs nothing, since products cost their
    /// packaging lines on read.
    /// </summary>
    internal static async Task<bool> RepriceAsync(
        TinapayanRMSDbContext dbContext, RawMaterial material, decimal costBefore, CancellationToken cancellationToken)
    {
        if (material.Source != RawMaterialSource.Purchased)
        {
            return false;
        }

        var brandPrices = await dbContext.RawMaterialBrandPrices
            .Where(p => p.RawMaterialId == material.Id)
            .OrderBy(p => p.Id)
            .Select(p => new { p.SupplierId, p.Brand, p.PackUnitId, p.BaseUnitsPerPack, p.ContentsQuantity, p.ContentsUnitId, p.Price })
            .ToListAsync(cancellationToken);

        // The buffered cost only moves here on a first pricing, or back to 0 with the last price gone.
        var bufferedBefore = material.BufferedCostPerBaseUnit;
        var dearest = RawMaterialRules.ApplyBrandPrices(
            material, [.. brandPrices.Select(p => (p.SupplierId, p.Brand, p.Price, (decimal?)p.BaseUnitsPerPack))]);
        if (material.CostPerBaseUnit == costBefore)
        {
            return material.BufferedCostPerBaseUnit != bufferedBefore && material.Type == RawMaterialType.Ingredient;
        }

        // Nothing to log when the last price went: the material is simply unpriced again.
        if (dearest is { } index)
        {
            dbContext.RawMaterialPriceHistories.Add(new RawMaterialPriceHistory
            {
                RawMaterialId = material.Id,
                // The context's clock, as every time a save stamps (TinapayanRMSDbContext.Clock).
                Date = DateOnly.FromDateTime(dbContext.LocalNow()),
                PackUnitId = brandPrices[index].PackUnitId,
                BaseUnitsPerPack = brandPrices[index].BaseUnitsPerPack,
                ContentsQuantity = brandPrices[index].ContentsQuantity,
                ContentsUnitId = brandPrices[index].ContentsUnitId,
                SupplierId = brandPrices[index].SupplierId,
                Brand = brandPrices[index].Brand,
                Price = brandPrices[index].Price,
            });
        }

        return material.Type == RawMaterialType.Ingredient;
    }
}
