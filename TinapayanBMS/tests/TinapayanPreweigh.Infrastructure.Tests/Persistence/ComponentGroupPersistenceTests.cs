using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Infrastructure.Tests.Fixtures;
using TinapayanPreweigh.Tests.Common.Fixtures;

namespace TinapayanPreweigh.Infrastructure.Tests.Persistence;

[Collection(DatabaseCollection.Name)]
public class ComponentGroupPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ComponentGroupRepository CreateRepository() => new(CreateDbContextFactory());

    [Fact]
    public async Task Groups_come_in_their_order_then_by_name()
    {
        await AddGroupAsync("Wet", 3);
        await AddGroupAsync("Main", 1);
        await AddGroupAsync("Dry", 2);
        await AddGroupAsync("Bowl", 2);

        var groups = await CreateRepository().GetAllAsync(Cancellation);

        groups.Select(g => g.Name).Should().Equal("Main", "Bowl", "Dry", "Wet");
    }

    [Fact]
    public async Task A_group_is_added_and_then_updated()
    {
        var repository = CreateRepository();

        var id = await repository.SaveAsync(new ComponentGroup { Name = " Wet ", SortOrder = 3 }, Cancellation);
        await repository.SaveAsync(new ComponentGroup { Id = id, Name = "Liquids", SortOrder = 4, UseByHours = 12 }, Cancellation);

        var saved = (await repository.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        (saved.Id, saved.Name, saved.SortOrder, saved.UseByHours).Should().Be((id, "Liquids", 4, 12));
    }

    [Fact]
    public async Task A_name_taken_in_another_case_is_refused_by_the_database()
    {
        await AddGroupAsync("Dry", 2);

        var refused = () => CreateRepository().SaveAsync(new ComponentGroup { Name = "dry", SortOrder = 5 }, Cancellation);

        await refused.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task A_group_any_mix_weighs_into_cant_be_deleted()
    {
        var dry = await AddGroupAsync("Dry", 2);
        var parts = new MixLinePartRepository(CreateDbContextFactory());
        await parts.SetAsync(7, 5, [new(dry.Id, null)], "Pandesal Dough: Salt", Cancellation);
        await parts.SetAsync(7, 6, [new(dry.Id, null)], "Pandesal Dough: Sugar", Cancellation);

        var refused = () => CreateRepository().DeleteAsync(dry.Id, Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("1 mix weighs part of a batch into Dry. Move those parts to another group on the Mixes screen first.");
    }

    [Fact]
    public async Task Deleting_a_group_leaves_its_packs_with_its_name()
    {
        var wet = await AddGroupAsync("Wet", 3);
        await new PackRepository(CreateDbContextFactory()).RecordAsync(new PrepSession
        {
            PreparedAt = new DateTime(2026, 11, 2, 5, 0, 0),
            SourceDescription = "Pandesal Dough",
            Packs =
            [
                new Pack
                {
                    MixName = "Pandesal Dough", RoleName = "Dough", BatchNumber = 1, GroupId = wet.Id, GroupName = "Wet", TotalGrams = 600m,
                    PreparedAt = new DateTime(2026, 11, 2, 5, 0, 0), Lines = [new PackLine { RmsIngredientId = 3, IngredientName = "Water", Grams = 600m }],
                },
            ],
        }, Cancellation);

        await CreateRepository().DeleteAsync(wet.Id, Cancellation);

        var pack = (await new PackRepository(CreateDbContextFactory()).GetAsync(PackStatus.OnHand, Cancellation)).Single();
        (pack.GroupId, pack.GroupName).Should().Be((null, "Wet"));
    }
}
