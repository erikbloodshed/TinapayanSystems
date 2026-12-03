using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Queries;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class RawMaterialUnitRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IRawMaterialUnitRepository
{
    public Task<IReadOnlyList<RawMaterialUnit>> GetForRawMaterialAsync(int rawMaterialId, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(dbContext => RawMaterialReads.GetUnitsAsync(dbContext, rawMaterialId, cancellationToken), cancellationToken);

    public async Task AddAsync(RawMaterialUnit unit, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await AddAsync(dbContext, unit, cancellationToken);
    }

    public async Task UpdateAsync(RawMaterialUnit unit, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await UpdateAsync(dbContext, unit, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await DeleteAsync(dbContext, id, cancellationToken);
    }

    /// <summary>
    /// Adds the unit and saves it, rejecting a non-positive multiplier, a packaging material's own base
    /// unit, and a unit the material already has. A standard unit takes its fixed multiplier.
    /// </summary>
    internal static async Task AddAsync(TinapayanRMSDbContext dbContext, RawMaterialUnit unit, CancellationToken cancellationToken)
    {
        var material = await dbContext.RawMaterials
            .Where(m => m.Id == unit.RawMaterialId)
            .Select(m => new { m.Type, m.BaseUnitId })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"Raw material {unit.RawMaterialId} does not exist.");

        var baseUnitsPerUnit = await MultiplierToSaveAsync(dbContext, material.Type, material.BaseUnitId, unit, cancellationToken);
        UnitConversionRules.EnsureValidMultiplier(baseUnitsPerUnit);

        RawMaterialRules.EnsureNotTheBaseUnit(material.BaseUnitId, unit.UnitOfMeasureId);
        await EnsureNotAlreadyAddedAsync(dbContext, unit.RawMaterialId, unit.UnitOfMeasureId, excludeId: 0, cancellationToken);

        dbContext.RawMaterialUnits.Add(new RawMaterialUnit
        {
            RawMaterialId = unit.RawMaterialId,
            UnitOfMeasureId = unit.UnitOfMeasureId,
            BaseUnitsPerUnit = baseUnitsPerUnit,
            Description = unit.Description,
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Changes the unit, multiplier or description of <paramref name="unit"/>, which must belong to its
    /// RawMaterialId, and saves it. A standard unit takes its fixed multiplier. No cost moves: each brand price holds the
    /// size of its own pack (RawMaterialBrandPrice.BaseUnitsPerPack), recipe lines are in grams, and packaging lines are
    /// costed from the unit's multiplier as they're read.
    /// </summary>
    internal static async Task UpdateAsync(TinapayanRMSDbContext dbContext, RawMaterialUnit unit, CancellationToken cancellationToken)
    {
        var existing = await dbContext.RawMaterialUnits
            .Include(u => u.RawMaterial)
            .FirstOrDefaultAsync(u => u.Id == unit.Id && u.RawMaterialId == unit.RawMaterialId, cancellationToken)
            ?? throw new BusinessRuleException($"Raw material unit {unit.Id} does not exist.");

        var material = existing.RawMaterial!;
        var baseUnitsPerUnit = await MultiplierToSaveAsync(dbContext, material.Type, material.BaseUnitId, unit, cancellationToken);
        UnitConversionRules.EnsureValidMultiplier(baseUnitsPerUnit);
        RawMaterialRules.EnsureNotTheBaseUnit(material.BaseUnitId, unit.UnitOfMeasureId);
        await EnsureNotAlreadyAddedAsync(dbContext, existing.RawMaterialId, unit.UnitOfMeasureId, existing.Id, cancellationToken);

        existing.UnitOfMeasureId = unit.UnitOfMeasureId;
        existing.BaseUnitsPerUnit = baseUnitsPerUnit;
        existing.Description = unit.Description;

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Removes the unit and saves, unless (for packaging) a packaging line still uses it. No price is in it: each brand
    /// price and price history entry has a pack of its own.
    /// </summary>
    internal static async Task DeleteAsync(TinapayanRMSDbContext dbContext, int id, CancellationToken cancellationToken)
    {
        var unit = await dbContext.RawMaterialUnits
            .Include(u => u.UnitOfMeasure)
            .Include(u => u.RawMaterial)
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new BusinessRuleException($"Raw material unit {id} does not exist.");

        // Recipe lines are in grams, so only a packaging material's units are ever on a line.
        if (unit.RawMaterial!.Type == RawMaterialType.Packaging)
        {
            var lineCount = await dbContext.PackagingLines.CountAsync(l => l.UnitId == id, cancellationToken);
            if (lineCount > 0)
            {
                throw new BusinessRuleException(
                    $"'{unit.UnitOfMeasure!.Name}' is used by {lineCount} packaging {(lineCount == 1 ? "line" : "lines")}. Change those to another unit first.");
            }

            var setCount = await dbContext.SubAssemblyPackagingLines.CountAsync(l => l.UnitId == id, cancellationToken);
            if (setCount > 0)
            {
                throw new BusinessRuleException(
                    $"'{unit.UnitOfMeasure!.Name}' is used by {setCount} packaging set {(setCount == 1 ? "line" : "lines")}. Change those to another unit first.");
            }
        }

        dbContext.RawMaterialUnits.Remove(unit);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The multiplier <paramref name="unit"/> is saved with: a standard unit's fixed one when it and the material's base
    /// unit are of the same kind (StandardUnitRules: a kilogram of an ingredient is 1,000 g, whatever was sent), else
    /// the one sent.
    /// </summary>
    private static async Task<decimal> MultiplierToSaveAsync(
        TinapayanRMSDbContext dbContext, RawMaterialType type, int? baseUnitId, RawMaterialUnit unit, CancellationToken cancellationToken)
    {
        var unitsOfMeasure = await dbContext.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => u.Id == unit.UnitOfMeasureId || u.Id == baseUnitId)
            .ToListAsync(cancellationToken);

        var unitOfMeasure = unitsOfMeasure.FirstOrDefault(u => u.Id == unit.UnitOfMeasureId);
        var baseUnit = unitsOfMeasure.FirstOrDefault(u => u.Id == baseUnitId);

        return unitOfMeasure is not null && StandardUnitRules.BaseUnitsPerUnit(unitOfMeasure, type, baseUnit) is { } standard
            ? standard
            : unit.BaseUnitsPerUnit;
    }

    /// <summary>A material can have each unit of measure only once; the unique index would otherwise report it as a duplicate name.</summary>
    private static async Task EnsureNotAlreadyAddedAsync(
        TinapayanRMSDbContext dbContext, int rawMaterialId, int unitOfMeasureId, int excludeId, CancellationToken cancellationToken)
    {
        RawMaterialRules.EnsureUnitNotAlreadyAdded(await dbContext.RawMaterialUnits
            .AnyAsync(u => u.RawMaterialId == rawMaterialId && u.UnitOfMeasureId == unitOfMeasureId && u.Id != excludeId, cancellationToken));
    }
}
