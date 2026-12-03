using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Moves each packaging line entered in an alternative unit (RawMaterialUnit), before those were retired (2026-12-04), onto
/// a unit of measure: the same unit, its quantity as it was, when that's a standard unit of the material's kind holding what
/// the alternative unit did (Scotch Tape's inches, measured in millimetres); else into the material's base unit, its quantity
/// times what the unit held, as one typed per unit (a line typed as pieces per unit is saved that way once its packaging
/// changes, PackagingLineRow.FromSaved). Each line's alternative unit is cleared, so nothing is moved twice. No cost moves:
/// each line holds what it did in base units.
/// </summary>
internal static class PackagingLineUnitsUpgrade
{
    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var lines = await dbContext.PackagingLines.Where(l => l.LegacyUnitId != null).ToListAsync(cancellationToken);
        var setLines = await dbContext.SubAssemblyPackagingLines.Where(l => l.LegacyUnitId != null).ToListAsync(cancellationToken);
        if (lines.Count == 0 && setLines.Count == 0)
        {
            return;
        }

        List<int> unitIds = [.. lines.Select(l => l.LegacyUnitId!.Value).Concat(setLines.Select(l => l.LegacyUnitId!.Value)).Distinct()];
        var units = await dbContext.RawMaterialUnits
            .AsNoTracking()
            .Include(u => u.UnitOfMeasure)
            .Include(u => u.RawMaterial)
            .ThenInclude(m => m!.BaseUnit)
            .Where(u => unitIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        foreach (var line in lines)
        {
            var unit = units[line.LegacyUnitId!.Value];
            if (StandardUnitOf(unit) is { } unitOfMeasureId)
            {
                line.UnitOfMeasureId = unitOfMeasureId;
            }
            else
            {
                var authoredValue = line.AuthoredField == PackagingLineAuthoredField.QtyPerUnit ? line.QtyPerUnit : line.UnitsPerPackagingUnit;
                var baseQty = UnitConversionRules.ToBaseQuantity(ProductRules.ReconcileReciprocal(line.AuthoredField, authoredValue).QtyPerUnit, unit.BaseUnitsPerUnit);
                (line.QtyPerUnit, line.UnitsPerPackagingUnit) = ProductRules.ReconcileReciprocal(PackagingLineAuthoredField.QtyPerUnit, baseQty);
                line.AuthoredField = PackagingLineAuthoredField.QtyPerUnit;
            }

            line.LegacyUnitId = null;
        }

        foreach (var line in setLines)
        {
            var unit = units[line.LegacyUnitId!.Value];
            if (StandardUnitOf(unit) is { } unitOfMeasureId)
            {
                line.UnitOfMeasureId = unitOfMeasureId;
            }
            else
            {
                line.QtyPerSet = UnitConversionRules.ToBaseQuantity(line.QtyPerSet, unit.BaseUnitsPerUnit);
            }

            line.LegacyUnitId = null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    // The unit of measure a line in <unit> keeps, when it's one a line can be in (StandardUnitsOf, as LineChecks and the
    // readers have it: not the base unit, nor one of its size) holding what <unit> did; null when its quantity goes into
    // base units instead, which a unit of the base unit's size leaves as it was.
    private static int? StandardUnitOf(RawMaterialUnit unit) =>
        unit.UnitOfMeasure is { } unitOfMeasure && unit.RawMaterial is { } material
        && StandardUnitRules.StandardUnitsOf([unitOfMeasure], material.Type, material.BaseUnit) is [var standard]
        && standard.BaseUnitsPerUnit == unit.BaseUnitsPerUnit
            ? unitOfMeasure.Id
            : null;
}
