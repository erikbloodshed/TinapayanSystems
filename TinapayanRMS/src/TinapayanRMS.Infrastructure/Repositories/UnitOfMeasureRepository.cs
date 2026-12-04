using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class UnitOfMeasureRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IUnitOfMeasureRepository
{
    public Task<IReadOnlyList<UnitOfMeasure>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<UnitOfMeasure>(
            $"SELECT {Columns.Of<UnitOfMeasure>("u")} FROM units_of_measure u ORDER BY u.name", null, cancellationToken);

    public async Task AddAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken)
    {
        unitOfMeasure.Name = UnitOfMeasureRules.NormalizeName(unitOfMeasure.Name);
        unitOfMeasure.Abbreviation = UnitOfMeasureRules.NormalizeAbbreviation(unitOfMeasure.Abbreviation);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.UnitsOfMeasure.Add(unitOfMeasure);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await dbContext.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == unitOfMeasure.Id, cancellationToken)
            ?? throw new BusinessRuleException($"Unit of measure {unitOfMeasure.Id} does not exist.");

        var before = new UnitOfMeasure { Id = existing.Id, Name = existing.Name, Abbreviation = existing.Abbreviation };
        existing.Name = UnitOfMeasureRules.NormalizeName(unitOfMeasure.Name);
        existing.Abbreviation = UnitOfMeasureRules.NormalizeAbbreviation(unitOfMeasure.Abbreviation);
        if (existing.Name != before.Name || existing.Abbreviation != before.Abbreviation)
        {
            await EnsurePackagingLinesHoldAsMuchAsync(dbContext, before, existing, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Refuses renaming <paramref name="before"/> to <paramref name="after"/>'s name when that would change what a packaging line
    /// holds: a line's unit is costed through the size its name gives it (StandardUnitRules), as is its material's base
    /// unit, so a line in inches renamed to "inch roll", or a tape's millimetres renamed to "tape", would read its quantity
    /// in the base unit and cost a fraction of what it did.
    /// </summary>
    private static async Task EnsurePackagingLinesHoldAsMuchAsync(
        TinapayanRMSDbContext dbContext, UnitOfMeasure before, UnitOfMeasure after, CancellationToken cancellationToken)
    {
        var id = before.Id;
        var lines = await dbContext.PackagingLines.AsNoTracking()
            .Where(l => l.UnitOfMeasureId != null && (l.UnitOfMeasureId == id || l.PackagingMaterial!.BaseUnitId == id))
            .Select(l => new { Unit = l.UnitOfMeasure!, l.PackagingMaterial!.Type, l.PackagingMaterial.BaseUnit, l.PackagingMaterial.Name })
            .ToListAsync(cancellationToken);
        var setLines = await dbContext.SubAssemblyPackagingLines.AsNoTracking()
            .Where(l => l.UnitOfMeasureId != null && (l.UnitOfMeasureId == id || l.PackagingMaterial!.BaseUnitId == id))
            .Select(l => new { Unit = l.UnitOfMeasure!, l.PackagingMaterial!.Type, l.PackagingMaterial.BaseUnit, l.PackagingMaterial.Name })
            .ToListAsync(cancellationToken);

        UnitOfMeasure? As(UnitOfMeasure? unit, UnitOfMeasure named) => unit?.Id == id ? named : unit;
        var moved = lines.Concat(setLines)
            .Where(l => StandardUnitRules.BaseUnitsPerUnit(As(l.Unit, before)!, l.Type, As(l.BaseUnit, before))
                != StandardUnitRules.BaseUnitsPerUnit(As(l.Unit, after)!, l.Type, As(l.BaseUnit, after)))
            .ToList();
        if (moved.Count > 0)
        {
            throw new BusinessRuleException(
                $"'{before.Name}' can't be renamed '{after.Name}': {moved.Count} packaging {(moved.Count == 1 ? "line" : "lines")} of "
                + $"{string.Join(", ", moved.Select(l => l.Name).Distinct().Order())} would no longer hold what {(moved.Count == 1 ? "it does" : "they do")}, "
                + "since a unit's name says its size. Give it another name of the same unit, or change those lines first.");
        }
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        // A retired alternative unit naming it holds nothing up: no screen shows one to take out, and the data upgrades that
        // read them have run as the database opened. Without this its foreign key would refuse the delete as "in use".
        await dbContext.RawMaterialUnits.Where(u => u.UnitOfMeasureId == id).ExecuteDeleteAsync(cancellationToken);
        await dbContext.UnitsOfMeasure.Where(u => u.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
