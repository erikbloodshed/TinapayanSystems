using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.Settings;

/// <summary>Settings' Monthly Costs table's Save: every row at once, no month twice, refused with why.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MonthlyCostEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly October = new(2026, 10, 1);
    private static readonly DateOnly November = new(2026, 11, 1);

    private MonthlyCostEditor CreateEditor() => new(new MonthlyCostRepository(CreateDbContextFactory()), CreateUnitOfWork());

    private static MonthlyCost Of(DateOnly month, int id = 0) =>
        new() { Id = id, Month = month, IngredientsUsed = 500_000m, LaborCost = 150_000m, OverheadCost = 100_000m, AdministrativeCost = 60_000m };

    [Test]
    public async Task One_save_adds_changes_and_deletes_and_a_month_deleted_can_be_added_again()
    {
        var editor = CreateEditor();
        await editor.SaveAsync(new([Of(October), Of(November)], [], []), Cancellation);
        var stored = await editor.GetAllAsync(Cancellation);
        stored.Select(c => c.Month).Should().Equal(November, October);

        await editor.SaveAsync(new([Of(November)], [Of(new(2026, 9, 1), stored[1].Id)], [stored[0].Id]), Cancellation);

        (await editor.GetAllAsync(Cancellation)).Select(c => c.Month).Should().Equal(November, new DateOnly(2026, 9, 1));
    }

    [Test]
    public async Task Saved_months_can_be_swapped_or_each_moved_by_one()
    {
        var editor = CreateEditor();
        await editor.SaveAsync(new([Of(October), Of(November)], [], []), Cancellation);
        var stored = await editor.GetAllAsync(Cancellation);
        var (november, october) = (stored[0].Id, stored[1].Id);

        await editor.SaveAsync(new([], [Of(October, november), Of(November, october)], []), Cancellation);
        (await editor.GetAllAsync(Cancellation)).Select(c => (c.Month, c.Id)).Should().Equal((November, october), (October, november));

        var september = new DateOnly(2026, 9, 1);
        await editor.SaveAsync(new([], [Of(October, october), Of(september, november)], []), Cancellation);
        (await editor.GetAllAsync(Cancellation)).Select(c => (c.Month, c.Id)).Should().Equal((October, october), (september, november));
    }

    [Test]
    public async Task A_month_given_twice_or_there_already_is_refused_and_nothing_is_written()
    {
        var editor = CreateEditor();
        editor.Invoking(e => e.EnsureValid(new([Of(November), Of(November)], [], []))).Should().Throw<BusinessRuleException>()
            .WithMessage("There are two rows for Nov 2026. Remove one.");

        await editor.SaveAsync(new([Of(November)], [], []), Cancellation);
        await editor.Awaiting(e => e.SaveAsync(new([Of(October), Of(November)], [], []), Cancellation)).Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("There are two rows for Nov 2026. Remove one.");
        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle();
    }

    [Test]
    public async Task An_included_month_with_a_cost_missing_is_refused_before_anything_is_written()
    {
        var editor = CreateEditor();
        var partial = new MonthlyCost { Month = November, LaborCost = 150_000m };

        await editor.Awaiting(e => e.SaveAsync(new([Of(October), partial], [], []), Cancellation)).Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Enter every cost of Nov 2026, or clear its Include box.");
        (await editor.GetAllAsync(Cancellation)).Should().BeEmpty();

        partial.IsIncluded = false;
        await editor.SaveAsync(new([partial], [], []), Cancellation);
        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle(c => c.LaborCost == 150_000m && c.IngredientsUsed == null);
    }
}
