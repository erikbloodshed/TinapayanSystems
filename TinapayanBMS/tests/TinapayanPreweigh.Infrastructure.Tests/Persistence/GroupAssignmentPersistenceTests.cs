using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Enums;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Infrastructure.Tests.Fixtures;
using TinapayanPreweigh.Tests.Common.Fixtures;

namespace TinapayanPreweigh.Infrastructure.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public class GroupAssignmentPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private GroupAssignmentRepository CreateRepository() => new(CreateDbContextFactory());

    [Fact]
    public async Task Each_scope_keeps_one_assignment_per_thing_and_setting_it_again_moves_it()
    {
        var dry = await AddGroupAsync("Dry", 2);
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();

        await repository.SetAsync(AssignmentKey.ForIngredient(2), dry.Id, "Sugar", Cancellation);
        await repository.SetAsync(AssignmentKey.ForMixLine(11, 2), wet.Id, "Syrup: Sugar", Cancellation);
        await repository.SetAsync(AssignmentKey.ForCategory(100), dry.Id, "Sweeteners", Cancellation);
        await repository.SetAsync(AssignmentKey.ForIngredient(2), wet.Id, "Sugar, White", Cancellation);

        var saved = await repository.GetAllAsync(Cancellation);
        saved.Select(a => (a.Scope, a.RmsCategoryId, a.RmsIngredientId, a.RmsSubAssemblyId, a.GroupId, a.CachedName)).Should().BeEquivalentTo(
        [
            (AssignmentScope.Ingredient, (int?)null, (int?)2, (int?)null, wet.Id, "Sugar, White"),
            (AssignmentScope.MixLine, (int?)null, (int?)2, (int?)11, wet.Id, "Syrup: Sugar"),
            (AssignmentScope.Category, (int?)100, (int?)null, (int?)null, dry.Id, "Sweeteners"),
        ]);
    }

    [Fact]
    public async Task Setting_no_group_takes_the_assignment_away()
    {
        var dry = await AddGroupAsync("Dry", 2);
        var repository = CreateRepository();
        await repository.SetAsync(AssignmentKey.ForIngredient(2), dry.Id, "Sugar", Cancellation);

        await repository.SetAsync(AssignmentKey.ForIngredient(2), null, "Sugar", Cancellation);
        await repository.SetAsync(AssignmentKey.ForIngredient(9), null, "Never assigned", Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_that_isnt_there_is_refused()
    {
        var refused = () => CreateRepository().SetAsync(AssignmentKey.ForIngredient(2), 999, "Sugar", Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("That group is no longer there.*");
    }
}
