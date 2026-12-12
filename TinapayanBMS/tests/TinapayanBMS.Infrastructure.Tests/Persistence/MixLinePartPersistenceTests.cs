using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MixLinePartPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Dough = 10;
    private const int Syrup = 11;
    private const int Sugar = 2;

    private MixLinePartRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task Setting_a_lines_parts_replaces_that_lines_parts_only()
    {
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();
        await repository.SetAsync(Syrup, Sugar, [new(wet.Id, null)], "Syrup: Sugar", Cancellation);
        await repository.SetAsync(Dough, Sugar, [new(wet.Id, null)], "Dough: Sugar", Cancellation);

        await repository.SetAsync(Dough, Sugar, [new(main.Id, null), new(wet.Id, 300m)], "Sweet Dough: Sugar", Cancellation);

        var saved = await repository.GetAllAsync(Cancellation);
        saved.Select(p => (p.RmsSubAssemblyId, p.RmsIngredientId, p.GroupId, p.Grams, p.CachedName)).Should().BeEquivalentTo(
        [
            (Syrup, Sugar, wet.Id, (decimal?)null, "Syrup: Sugar"),
            (Dough, Sugar, main.Id, (decimal?)null, "Sweet Dough: Sugar"),
            (Dough, Sugar, wet.Id, (decimal?)300m, "Sweet Dough: Sugar"),
        ]);
    }

    [Test]
    public async Task Setting_no_parts_puts_the_line_back_together()
    {
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();
        await repository.SetAsync(Dough, Sugar, [new(main.Id, null), new(wet.Id, 300m)], "Dough: Sugar", Cancellation);

        await repository.SetAsync(Dough, Sugar, [], "Dough: Sugar", Cancellation);

        (await repository.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task Saving_a_mix_replaces_the_parts_of_the_lines_given_and_leaves_a_line_gone_from_the_recipe_as_it_was()
    {
        const int Flour = 1, Butter = 3;
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();
        await repository.SetAsync(Dough, Butter, [new(wet.Id, null)], "Dough: Butter", Cancellation);
        var opened = await repository.GetMixAsync(Dough, Cancellation);

        await repository.SaveMixAsync(
            Dough, " Sweet Dough ", [new(Flour, "Flour", []), new(Sugar, "Sugar", [new(main.Id, null), new(wet.Id, 30m)])], opened.Version, Cancellation);

        var saved = await repository.GetMixAsync(Dough, Cancellation);
        saved.Parts.Select(p => (p.RmsIngredientId, p.GroupId, p.Grams, p.CachedName)).Should().BeEquivalentTo(
        [
            (Butter, wet.Id, (decimal?)null, "Dough: Butter"),
            (Sugar, main.Id, (decimal?)null, "Sweet Dough: Sugar"),
            (Sugar, wet.Id, (decimal?)30m, "Sweet Dough: Sugar"),
        ]);
        saved.Version.Should().NotBe(opened.Version, "every Save moves the mix's version on");
        (await repository.GetVersionsAsync(Cancellation)).Should().Equal(new Dictionary<int, uint> { [Dough] = saved.Version!.Value });
    }

    [Test]
    public async Task The_division_is_read_with_the_groups_in_their_order()
    {
        var wet = await AddGroupAsync("Wet", 3);
        var main = await AddGroupAsync("Main", 1);
        var repository = CreateRepository();
        await repository.SetAsync(Dough, Sugar, [new(wet.Id, null)], "Dough: Sugar", Cancellation);

        var division = await repository.GetDivisionAsync(Cancellation);

        division.Groups.Select(g => g.Id).Should().Equal(main.Id, wet.Id);
        division.Parts.Should().ContainSingle().Which.Should().Match<MixLinePart>(p => p.RmsIngredientId == Sugar && p.GroupId == wet.Id);
    }

    [Test]
    public async Task A_mix_never_divided_has_no_version_until_its_first_Save()
    {
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();

        (await repository.GetMixAsync(Dough, Cancellation)).Should().Match<SavedMixDivision>(d => d.Parts.Count == 0 && d.Version == null);
        await repository.SaveMixAsync(Dough, "Dough", [new(Sugar, "Sugar", [new(wet.Id, null)])], null, Cancellation);

        (await repository.GetMixAsync(Dough, Cancellation)).Version.Should().NotBeNull();
    }

    [Test]
    public async Task A_Save_over_one_made_since_the_mix_was_opened_is_refused_and_changes_nothing()
    {
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();
        await repository.SetAsync(Dough, Sugar, [new(wet.Id, null)], "Dough: Sugar", Cancellation);
        var opened = (await repository.GetMixAsync(Dough, Cancellation)).Version;
        await repository.SaveMixAsync(Dough, "Dough", [new(Sugar, "Sugar", [new(main.Id, null), new(wet.Id, 50m)])], opened, Cancellation);

        var stale = () => repository.SaveMixAsync(Dough, "Dough", [new(Sugar, "Sugar", [])], opened, Cancellation);

        (await stale.Should().ThrowAsync<SavedSinceException>()).WithMessage(SavedVersionRules.SavedSinceText("Dough"));
        (await repository.GetAllAsync(Cancellation)).Should().HaveCount(2);
    }

    [Test]
    public async Task A_first_Save_over_a_first_Save_made_since_is_refused()
    {
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();
        await repository.SaveMixAsync(Dough, "Dough", [new(Sugar, "Sugar", [new(wet.Id, null)])], null, Cancellation);

        var alsoFirst = () => repository.SaveMixAsync(Dough, "Dough", [new(Sugar, "Sugar", [])], null, Cancellation);

        await alsoFirst.Should().ThrowAsync<SavedSinceException>();
        (await repository.GetAllAsync(Cancellation)).Should().ContainSingle();
    }

    [Test]
    public async Task A_group_that_isnt_there_is_refused()
    {
        var refused = () => CreateRepository().SetAsync(Dough, Sugar, [new(999, null)], "Dough: Sugar", Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("That group is no longer there.*");
    }

    [Test]
    public async Task A_line_has_one_part_per_group_one_rest_and_no_part_without_grams_above_0()
    {
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3);
        var repository = CreateRepository();

        var twoInOneGroup = () => repository.SetAsync(Dough, Sugar, [new(main.Id, null), new(main.Id, 300m)], "Dough: Sugar", Cancellation);
        var twoRests = () => repository.SetAsync(Dough, Sugar, [new(main.Id, null), new(wet.Id, null)], "Dough: Sugar", Cancellation);
        var noGrams = () => repository.SetAsync(Dough, Sugar, [new(main.Id, null), new(wet.Id, 0m)], "Dough: Sugar", Cancellation);

        await twoInOneGroup.Should().ThrowAsync<DbUpdateException>();
        await twoRests.Should().ThrowAsync<DbUpdateException>();
        await noGrams.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task A_part_keeps_its_grams_to_four_places()
    {
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3);
        await CreateRepository().SetAsync(Dough, Sugar, [new(main.Id, null), new(wet.Id, 12.3456m)], "Dough: Sugar", Cancellation);

        await using var dbContext = CreateDbContext();
        (await dbContext.MixLineParts.SingleAsync(p => p.GroupId == wet.Id, Cancellation)).Should().Match<MixLinePart>(p => p.Grams == 12.3456m);
    }
}
