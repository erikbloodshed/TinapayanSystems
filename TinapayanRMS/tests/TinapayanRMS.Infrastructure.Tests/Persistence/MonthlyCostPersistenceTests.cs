using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>What each month cost the business: kept a row a month, an amount not known yet as none.</summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class MonthlyCostPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private MonthlyCostRepository CreateRepository() => new(CreateDbContextFactory());

    private static MonthlyCost Of(DateOnly month) =>
        new() { Month = month, IngredientsUsed = 500_000.25m, LaborCost = 150_000m, OverheadCost = 100_000m, AdministrativeCost = 0m };

    [Test]
    public async Task Months_are_kept_as_typed_and_read_the_latest_first()
    {
        var repository = CreateRepository();
        var october = new MonthlyCost { Month = new(2026, 10, 1), IsIncluded = false, LaborCost = 140_000m };
        await repository.AddAsync(october, Cancellation);
        await repository.AddAsync(Of(new(2026, 11, 1)), Cancellation);

        var stored = await repository.GetAllAsync(Cancellation);
        stored.Select(c => (c.Month, c.IsIncluded, c.IngredientsUsed, c.LaborCost, c.OverheadCost, c.AdministrativeCost)).Should().Equal(
            (new DateOnly(2026, 11, 1), true, 500_000.25m, 150_000m, 100_000m, 0m),
            (new DateOnly(2026, 10, 1), false, null, 140_000m, null, null));

        await repository.UpdateAsync(
            new MonthlyCost { Id = october.Id, Month = new(2026, 9, 1), IngredientsUsed = 1m, LaborCost = 2m, OverheadCost = 3m, AdministrativeCost = 4m }, Cancellation);
        (await repository.GetAllAsync(Cancellation)).Single(c => c.Id == october.Id).Should().BeEquivalentTo(
            new MonthlyCost { Id = october.Id, Month = new(2026, 9, 1), IsIncluded = true, IngredientsUsed = 1m, LaborCost = 2m, OverheadCost = 3m, AdministrativeCost = 4m });

        await repository.DeleteAsync(october.Id, Cancellation);
        (await repository.GetAllAsync(Cancellation)).Should().ContainSingle(c => c.Month == new DateOnly(2026, 11, 1));
        await repository.Awaiting(r => r.UpdateAsync(october, Cancellation)).Should().ThrowAsync<BusinessRuleException>().WithMessage("*were deleted*");
    }

    [Test]
    public async Task The_database_refuses_what_the_rules_would()
    {
        await CreateRepository().AddAsync(Of(new(2026, 11, 1)), Cancellation);

        await RefusedAsync(c => c.SetProperty(m => m.Month, new DateOnly(2026, 11, 2)));
        await RefusedAsync(c => c.SetProperty(m => m.LaborCost, -1m));
        await RefusedAsync(c => c.SetProperty(m => m.OverheadCost, (decimal?)null));
        await RefusedAsync(c => c.SetProperty(m => m.IngredientsUsed, 0m));
        await CreateRepository().Awaiting(r => r.AddAsync(Of(new(2026, 11, 1)), Cancellation)).Should().ThrowAsync<DbUpdateException>("a month is there once");
    }

    private async Task RefusedAsync(Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<MonthlyCost>> change)
    {
        await using var dbContext = CreateDbContext();
        var update = () => dbContext.MonthlyCosts.ExecuteUpdateAsync(change, Cancellation);
        await update.Should().ThrowAsync<Exception>();
    }
}
