using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class UnitOfMeasurePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private UnitOfMeasureRepository CreateRepository() => new(CreateDbContextFactory());

    private async Task<int> SeedCategoryAsync()
    {
        await using var dbContext = CreateDbContext();
        var category = new RawMaterialCategory { Name = "Flour" };
        dbContext.RawMaterialCategories.Add(category);
        await dbContext.SaveChangesAsync(Cancellation);
        return category.Id;
    }

    [Test]
    public async Task AddAsync_and_GetAllAsync_round_trip_a_custom_unit()
    {
        var repository = CreateRepository();

        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bag" }, Cancellation);

        var units = await repository.GetAllAsync(Cancellation);
        units.Should().Contain(u => u.Name == "bag" && u.Abbreviation == "bag");
    }

    [Test]
    public async Task A_unit_a_packaging_line_is_costed_through_is_renamed_only_to_a_name_of_the_same_size()
    {
        var millimetreId = await SeedUnitOfMeasureAsync("millimeter", "mm");
        var inchId = await SeedUnitOfMeasureAsync("inch", "in");
        int productId;
        await using (var dbContext = CreateDbContext())
        {
            var tape = new RawMaterial
            {
                Name = "Scotch Tape", Type = RawMaterialType.Packaging, Category = new RawMaterialCategory { Name = "Tapes", Type = RawMaterialCategoryType.Packaging },
                BaseUnitId = millimetreId, CostPerBaseUnit = 0.01m, BufferedCostPerBaseUnit = 0.01m,
            };
            var product = new Product { Name = "Ensaymada" };
            dbContext.AddRange(tape, product);
            await dbContext.SaveChangesAsync(Cancellation);
            productId = product.Id;
            dbContext.PackagingLines.Add(new PackagingLine
            {
                ProductId = productId, PackagingMaterialId = tape.Id, UnitOfMeasureId = inchId,
                AuthoredField = PackagingLineAuthoredField.QtyPerUnit, QtyPerUnit = 2m, UnitsPerPackagingUnit = 0.5m,
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var toAnotherSize = () => CreateRepository().UpdateAsync(new UnitOfMeasure { Id = inchId, Name = "inch roll", Abbreviation = "iroll" }, Cancellation);
        var theBaseUnitToAnotherKind = () => CreateRepository().UpdateAsync(new UnitOfMeasure { Id = millimetreId, Name = "tape", Abbreviation = "tp" }, Cancellation);

        await toAnotherSize.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("'inch' can't be renamed 'inch roll': 1 packaging line of Scotch Tape would no longer hold what it does*");
        await theBaseUnitToAnotherKind.Should().ThrowAsync<BusinessRuleException>().WithMessage("'millimeter' can't be renamed 'tape'*");

        // A name of the same size is fine: "inches" isn't one StandardUnitRules knows, but "in" still is.
        await CreateRepository().UpdateAsync(new UnitOfMeasure { Id = inchId, Name = "inches", Abbreviation = "in" }, Cancellation);
        await CreateRepository().UpdateAsync(new UnitOfMeasure { Id = millimetreId, Name = "millimetre", Abbreviation = "mm" }, Cancellation);
        (await CreateRepository().GetAllAsync(Cancellation)).Select(u => u.Name).Should().Contain(["inches", "millimetre"]);
    }

    [Test]
    public async Task UpdateAsync_renames_a_unit()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bag" }, Cancellation);
        var unit = (await repository.GetAllAsync(Cancellation)).Should().Contain(u => u.Name == "bag").Subject;

        await repository.UpdateAsync(new UnitOfMeasure { Id = unit.Id, Name = "sack", Abbreviation = "sk" }, Cancellation);

        var updated = (await repository.GetAllAsync(Cancellation)).Should().ContainSingle(u => u.Id == unit.Id).Subject;
        updated.Name.Should().Be("sack");
        updated.Abbreviation.Should().Be("sk");
    }

    [Test]
    public async Task AddAsync_lowercases_a_name_with_an_uppercase_letter()
    {
        var repository = CreateRepository();

        await repository.AddAsync(new UnitOfMeasure { Name = "Bag", Abbreviation = "bag" }, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().Contain(u => u.Name == "bag");
    }

    [Test]
    public async Task UpdateAsync_lowercases_a_name_with_an_uppercase_letter()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bag" }, Cancellation);
        var unit = (await repository.GetAllAsync(Cancellation)).Should().Contain(u => u.Name == "bag").Subject;

        await repository.UpdateAsync(new UnitOfMeasure { Id = unit.Id, Name = "Sack", Abbreviation = "sk" }, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().Contain(u => u.Name == "sack");
    }

    [Test]
    public async Task UpdateAsync_rejects_a_nonexistent_unit()
    {
        var act = () => CreateRepository().UpdateAsync(new UnitOfMeasure { Id = 999_999, Name = "ghost", Abbreviation = "gh" }, Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task DeleteAsync_removes_an_unused_unit()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bag" }, Cancellation);
        var unit = (await repository.GetAllAsync(Cancellation)).Should().Contain(u => u.Name == "bag").Subject;

        await repository.DeleteAsync(unit.Id, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().NotContain(u => u.Id == unit.Id);
    }

    [Test]
    public async Task Deleting_a_unit_that_is_in_use_is_blocked()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bag" }, Cancellation);
        var unit = (await repository.GetAllAsync(Cancellation)).Should().Contain(u => u.Name == "bag").Subject;
        var categoryId = await SeedCategoryAsync();

        var flour = new RawMaterial { Name = "Flour", CategoryId = categoryId, Source = RawMaterialSource.Purchased };
        await using (var dbContext = CreateDbContext())
        {
            dbContext.RawMaterials.Add(flour);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        // In use as the pack an ingredient's price is for.
        await SetPackPriceAsync(flour.Id, unit.Id, 25000m, 1250m);

        var act = () => repository.DeleteAsync(unit.Id, Cancellation);

        // ExecuteDeleteAsync issues a raw DELETE outside EF Core's change tracker, so an
        // FK violation surfaces as the driver's own PostgresException, not a DbUpdateException.
        await act.Should().ThrowAsync<Npgsql.PostgresException>();
    }

    // Retired 2026-12-04, alternative units have no screen left to take one out from, so one alone doesn't hold a unit up.
    [Test]
    public async Task A_unit_only_a_retired_alternative_unit_names_is_deleted_with_it()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "tray", Abbreviation = "tray" }, Cancellation);
        var tray = (await repository.GetAllAsync(Cancellation)).Single(u => u.Name == "tray");
        var categoryId = await SeedCategoryAsync();
        await using (var dbContext = CreateDbContext())
        {
            var egg = new RawMaterial { Name = "Egg", CategoryId = categoryId, Source = RawMaterialSource.Purchased };
            dbContext.RawMaterials.Add(egg);
            dbContext.RawMaterialUnits.Add(new RawMaterialUnit { RawMaterial = egg, UnitOfMeasureId = tray.Id, BaseUnitsPerUnit = 1500m });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        await repository.DeleteAsync(tray.Id, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().NotContain(u => u.Id == tray.Id);
        await using var check = CreateDbContext();
        (await check.RawMaterialUnits.AnyAsync(Cancellation)).Should().BeFalse();
        (await check.RawMaterials.CountAsync(Cancellation)).Should().Be(1, "the material stays");
    }

    [Test]
    public async Task Duplicate_unit_names_are_rejected()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bg1" }, Cancellation);

        var act = () => repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bg2" }, Cancellation);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task Duplicate_unit_abbreviations_are_rejected()
    {
        var repository = CreateRepository();
        await repository.AddAsync(new UnitOfMeasure { Name = "bag", Abbreviation = "bg" }, Cancellation);

        var act = () => repository.AddAsync(new UnitOfMeasure { Name = "sack", Abbreviation = "bg" }, Cancellation);

        await act.Should().ThrowAsync<DbUpdateException>();
    }
}
