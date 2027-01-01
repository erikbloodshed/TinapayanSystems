using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PackPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);

    private PackRepository CreateRepository() => new(CreateDbContextFactory());

    /// <summary>Two batches of Pandesal Dough, each a Main and a Wet pack, weighed as the worksheet weighs them (PackRules).</summary>
    private async Task<int> RecordPandesalAsync()
    {
        var main = await AddGroupAsync("Main", 1);
        var wet = await AddGroupAsync("Wet", 3, useByHours: 12);
        WeighLine flour = new(1, "Flour", 1000m);
        WeighLine water = new(2, "Water", 600m);
        var packs = PackRules.PacksFor(new WorksheetMix(7, "Pandesal Dough", "Dough", 2m, [flour, water]), [new(main, [flour]), new(wet, [water])], Weighed);
        return await CreateRepository().RecordAsync(
            new PrepSession { PreparedAt = Weighed, Source = PrepSource.Mixes, SourceDescription = "Pandesal Dough × 2", Packs = [.. packs] },
            Cancellation);
    }

    [Test]
    public async Task A_session_is_recorded_with_its_packs_and_their_lines()
    {
        await RecordPandesalAsync();
        var repository = CreateRepository();

        var packs = await repository.GetAsync(PackStatus.OnHand, Cancellation);

        packs.Select(p => (p.BatchNumber, p.GroupName, p.TotalGrams, p.UseBy)).Should().Equal(
            (1, "Main", 1000m, (DateTime?)null), (1, "Wet", 600m, Weighed.AddHours(12)), (2, "Main", 1000m, null), (2, "Wet", 600m, Weighed.AddHours(12)));
        (await repository.GetLinesAsync(packs[1].Id, Cancellation)).Select(l => (l.IngredientName, l.Grams)).Should().Equal(("Water", 600m));
    }

    [Test]
    public async Task A_session_with_no_packs_is_refused()
    {
        var refused = () => CreateRepository().RecordAsync(new PrepSession { PreparedAt = Weighed, SourceDescription = "Nothing" }, Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage("There is nothing to record: the worksheet has no packs.");
    }

    [Test]
    public async Task A_pack_is_used_discarded_with_its_reason_and_put_back_on_hand()
    {
        await RecordPandesalAsync();
        var repository = CreateRepository();
        var packs = await repository.GetAsync(PackStatus.OnHand, Cancellation);

        await repository.SetStatusAsync(packs[0].Id, packs[0].Version, PackStatus.Used, null, Cancellation);
        await repository.SetStatusAsync(packs[1].Id, packs[1].Version, PackStatus.Discarded, " spilt ", Cancellation);

        (await repository.GetAsync(PackStatus.OnHand, Cancellation)).Should().HaveCount(2);
        var used = (await repository.GetAsync(PackStatus.Used, Cancellation)).Single();
        used.ClosedAt.Should().NotBeNull();
        var discarded = (await repository.GetAsync(PackStatus.Discarded, Cancellation)).Single();
        discarded.DiscardReason.Should().Be("spilt");

        await repository.SetStatusAsync(discarded.Id, discarded.Version, PackStatus.OnHand, null, Cancellation);
        var back = (await repository.GetAsync(null, Cancellation)).Single(p => p.Id == discarded.Id);
        (back.Status, back.ClosedAt, back.DiscardReason).Should().Be((PackStatus.OnHand, (DateTime?)null, (string?)null));
    }

    [Test]
    public async Task A_change_made_over_another_PCs_change_is_refused()
    {
        await RecordPandesalAsync();
        var repository = CreateRepository();
        var pack = (await repository.GetAsync(PackStatus.OnHand, Cancellation))[0];
        await repository.SetStatusAsync(pack.Id, pack.Version, PackStatus.Used, null, Cancellation);

        var refused = () => repository.SetStatusAsync(pack.Id, pack.Version, PackStatus.Discarded, "dropped", Cancellation);

        await refused.Should().ThrowAsync<BusinessRuleException>().WithMessage(PackRepository.ChangedElsewhereText);
    }

    [Test]
    public async Task The_shelf_reads_only_batches_with_a_pack_on_hand_or_in_the_status_shown_with_all_their_packs()
    {
        await RecordPandesalAsync();
        var repository = CreateRepository();
        var packs = await repository.GetAsync(null, Cancellation);

        // The whole session used: its mix drops out of the on-hand view, but stays in the used one.
        foreach (var pack in packs)
        {
            await repository.SetStatusAsync(pack.Id, pack.Version, PackStatus.Used, null, Cancellation);
        }

        (await repository.GetShelfAsync(PackStatus.OnHand, Cancellation)).Should().BeEmpty();
        (await repository.GetShelfAsync(PackStatus.Used, Cancellation)).Should().HaveCount(4);

        // One put back: the on-hand view reads the whole session's mix again, used packs too, for its batches.
        var back = (await repository.GetAsync(PackStatus.Used, Cancellation))[0];
        await repository.SetStatusAsync(back.Id, back.Version, PackStatus.OnHand, null, Cancellation);
        (await repository.GetShelfAsync(PackStatus.OnHand, Cancellation)).Should().HaveCount(4);
        (await repository.GetShelfAsync(null, Cancellation)).Should().HaveCount(4);
    }
}
