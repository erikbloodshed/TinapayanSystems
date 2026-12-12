using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SavedPlanPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private SavedPlanRepository CreateRepository() => new(CreateDbContextFactory());

    private static SavedPlan Saturday(int id = 0, uint version = 0) => new()
    {
        Id = id,
        Version = version,
        Name = "  Saturday  ",
        SavedAt = new DateTime(2026, 11, 6, 17, 0, 0),
        MakeOn = new DateOnly(2026, 11, 7),
        HalfBatches = true,
        Lines =
        [
            new() { ProductId = 100, ProductName = "Pandesal", Units = 300m },
            new() { ProductId = 101, ProductName = "Ube Roll", Units = 40m },
        ],
    };

    [Test]
    public async Task A_plan_is_saved_with_its_lines_in_order_and_read_back_newest_first()
    {
        var repository = CreateRepository();
        await repository.SaveAsync(Saturday(), Cancellation);
        await repository.SaveAsync(Saturday(), Cancellation);
        var older = Saturday();
        older.Name = "Weekday";
        older.SavedAt = new DateTime(2026, 11, 1, 8, 0, 0);
        await repository.SaveAsync(older, Cancellation);

        var plans = await repository.GetAllAsync(Cancellation);

        plans.Select(p => p.Name).Should().Equal("Saturday", "Saturday", "Weekday");
        plans[0].Should().Match<SavedPlan>(p => p.MakeOn == new DateOnly(2026, 11, 7) && p.HalfBatches);
        plans[0].Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Pandesal", 300m), ("Ube Roll", 40m));
    }

    [Test]
    public async Task Saving_over_a_plan_replaces_its_lines()
    {
        var repository = CreateRepository();
        var saved = await repository.SaveAsync(Saturday(), Cancellation);

        var changed = Saturday(saved.Id, saved.Version);
        changed.Lines = [new() { ProductId = 101, ProductName = "Ube Roll", Units = 80m }];
        await repository.SaveAsync(changed, Cancellation);

        var plan = (await repository.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        plan.Lines.Select(l => (l.ProductId, l.Units)).Should().Equal((101, 80m));
    }

    [Test]
    public async Task What_was_made_and_left_over_is_saved_with_the_lines()
    {
        var repository = CreateRepository();
        var plan = Saturday();
        plan.Lines[0].MadeUnits = 290m;
        plan.Lines[0].LeftoverUnits = 12m;

        await repository.SaveAsync(plan, Cancellation);

        var line = (await repository.GetAllAsync(Cancellation)).Single().Lines[0];
        (line.MadeUnits, line.LeftoverUnits).Should().Be((290m, 12m));
        (await repository.GetAllAsync(Cancellation)).Single().Lines[1].MadeUnits.Should().BeNull();
    }

    [Test]
    public async Task A_save_or_delete_over_another_PCs_change_is_refused()
    {
        var repository = CreateRepository();
        var opened = await repository.SaveAsync(Saturday(), Cancellation);
        await repository.SaveAsync(Saturday(opened.Id, opened.Version), Cancellation);

        var save = () => repository.SaveAsync(Saturday(opened.Id, opened.Version), Cancellation);
        var delete = () => repository.DeleteAsync(opened.Id, opened.Version, Cancellation);

        await save.Should().ThrowAsync<SavedSinceException>().WithMessage(SavedVersionRules.SavedSinceText("Saturday"));
        await delete.Should().ThrowAsync<SavedSinceException>().WithMessage(SavedVersionRules.SavedSinceText("Saturday"));
    }

    [Test]
    public async Task A_plan_is_deleted_with_its_lines_and_one_already_gone_is_no_error()
    {
        var repository = CreateRepository();
        var saved = await repository.SaveAsync(Saturday(), Cancellation);

        await repository.DeleteAsync(saved.Id, saved.Version, Cancellation);
        await repository.DeleteAsync(saved.Id, saved.Version, Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_plan_that_cant_be_saved_is_refused_before_anything_is_written()
    {
        var empty = Saturday();
        empty.Lines = [];

        var save = () => CreateRepository().SaveAsync(empty, Cancellation);

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage(SavedPlanRules.NoLinesText);
        (await CreateRepository().GetAllAsync(Cancellation)).Should().BeEmpty();
    }
}
