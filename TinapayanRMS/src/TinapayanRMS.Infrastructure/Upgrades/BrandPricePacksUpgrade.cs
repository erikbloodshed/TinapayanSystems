using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Gives every brand price and price history entry a pack of its own (2026-12-03), from the alternative unit it was in
/// (UnitId): the pack is that unit's unit of measure, and it holds that unit's multiplier, so every cost stays as it was.
/// The contents read as they'd be typed: one of a standard pack (1 kg), else the largest standard unit that divides the
/// size (25 kg for a 25,000 g bag), else the base unit (1,500 g for a tray of eggs). A price per base unit had no unit, and
/// holds one base unit. The migration (BrandPricePacks) adds every size as 0, which marks the rows from before it. Each
/// one's UnitId is cleared, so no alternative unit is held by a price any more.
/// </summary>
internal static class BrandPricePacksUpgrade
{
    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var units = await dbContext.RawMaterialUnits.AsNoTracking().ToDictionaryAsync(u => u.Id, cancellationToken);
        var unitsOfMeasure = await dbContext.UnitsOfMeasure.AsNoTracking().ToListAsync(cancellationToken);
        var materials = await dbContext.RawMaterials.AsNoTracking()
            .Select(m => new { m.Id, m.Type, m.BaseUnitId })
            .ToDictionaryAsync(m => m.Id, m => (m.Type, BaseUnit: unitsOfMeasure.FirstOrDefault(u => u.Id == m.BaseUnitId)), cancellationToken);

        // Every row from before the migration: it added the pack's size as 0, which no saved pack holds.
        Pack PackOf(int rawMaterialId, int? unitId)
        {
            if (unitId is not { } id)
            {
                return new Pack(null, 1m, 1m, null);
            }

            var (type, baseUnit) = materials[rawMaterialId];
            return ContentsOf(units[id], unitsOfMeasure, type, baseUnit);
        }

        foreach (var price in await dbContext.RawMaterialBrandPrices.Where(p => p.BaseUnitsPerPack == 0m).ToListAsync(cancellationToken))
        {
            var pack = PackOf(price.RawMaterialId, price.UnitId);
            price.PackUnitId = pack.PackUnitId;
            price.BaseUnitsPerPack = pack.BaseUnitsPerPack;
            price.ContentsQuantity = pack.ContentsQuantity;
            price.ContentsUnitId = pack.ContentsUnitId;
            price.UnitId = null;
        }

        foreach (var entry in await dbContext.RawMaterialPriceHistories.Where(h => h.BaseUnitsPerPack == 0m).ToListAsync(cancellationToken))
        {
            var pack = PackOf(entry.RawMaterialId, entry.UnitId);
            entry.PackUnitId = pack.PackUnitId;
            entry.BaseUnitsPerPack = pack.BaseUnitsPerPack;
            entry.ContentsQuantity = pack.ContentsQuantity;
            entry.ContentsUnitId = pack.ContentsUnitId;
            entry.UnitId = null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A pack, as a price saves it: its unit, the base units it holds, and its contents as they'd be typed.</summary>
    private readonly record struct Pack(int? PackUnitId, decimal BaseUnitsPerPack, decimal ContentsQuantity, int? ContentsUnitId);

    /// <summary><paramref name="unit"/> as a pack holding its multiplier, its contents in the largest standard unit that divides it.</summary>
    private static Pack ContentsOf(RawMaterialUnit unit, IReadOnlyList<UnitOfMeasure> unitsOfMeasure, RawMaterialType type, UnitOfMeasure? baseUnit)
    {
        var size = unit.BaseUnitsPerUnit;
        var best = unitsOfMeasure
            .Select(u => (Unit: u, Size: StandardUnitRules.BaseUnitsPerUnit(u, type, baseUnit)))
            .Where(c => c.Size is > 1m && size % c.Size.Value == 0m)
            .OrderByDescending(c => c.Size)
            .ThenBy(c => c.Unit.Id != unit.UnitOfMeasureId)
            .FirstOrDefault();

        return best.Size is { } contentsSize
            ? new Pack(unit.UnitOfMeasureId, size, size / contentsSize, best.Unit.Id)
            : new Pack(unit.UnitOfMeasureId, size, size, null);
    }
}
