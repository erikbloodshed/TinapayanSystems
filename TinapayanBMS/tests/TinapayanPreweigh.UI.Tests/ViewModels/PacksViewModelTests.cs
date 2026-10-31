using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>
/// The Packs screen against a real database: the packs on hand by mix, the expired and the due soon, complete batches,
/// and a pack used, thrown away and put back, and a change refused when another PC made one first.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class PacksViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);

    private static readonly WeighLine Flour = new(1, "Flour", null, 1000m);
    private static readonly WeighLine Water = new(2, "Water", null, 600m);
    private static readonly WeighLine Sugar = new(3, "Sugar", null, 300m);

    private readonly TestClock _clock = new(Weighed.AddHours(1));

    /// <summary>
    /// Pandesal Dough in 1½ batches (Main and a 12-hour Wet each) and Ube Filling in 1 batch (Main), recorded at 5:30.
    /// </summary>
    private async Task AddPacksAsync()
    {
        var main = await AddGroupAsync("Main", 0);
        var wet = await AddGroupAsync("Wet", 1, useByHours: 12);
        IReadOnlyList<Pack> packs =
        [
            .. PackRules.PacksFor(new WorksheetMix(10, "Pandesal Dough", "Dough", 1.5m, [Flour, Water]), [new(main, [Flour]), new(wet, [Water])], Weighed),
            .. PackRules.PacksFor(new WorksheetMix(20, "Ube Filling", "Filling", 1m, [Sugar]), [new(main, [Sugar])], Weighed),
        ];
        await Repository().RecordAsync(
            new PrepSession { PreparedAt = Weighed, Source = PrepSource.Mixes, SourceDescription = "Test", Packs = [.. packs] }, Cancellation);
    }

    private PackRepository Repository() => new(CreateDbContextFactory(), _clock);

    private PacksViewModel CreateViewModel()
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        return new PacksViewModel(Repository(), _clock, new LoggerConfiguration().CreateLogger());
    }

    private static PackRow Row(PacksViewModel viewModel, string mix, int batch, string group) =>
        viewModel.Packs.Single(p => p.MixName == mix && p.Pack.BatchNumber == batch && p.Group == group);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        condition().Should().BeTrue("the screen should have settled");
    }

    [Fact]
    public async Task The_packs_on_hand_are_listed_by_mix_with_their_complete_batches()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Packs.Select(p => (p.Mix.Title, p.BatchText, p.Group, p.Grams)).Should().Equal(
            ("Pandesal Dough · 1½ batches complete · 4 packs", "1 of 2", "Main", 1000m),
            ("Pandesal Dough · 1½ batches complete · 4 packs", "1 of 2", "Wet", 600m),
            ("Pandesal Dough · 1½ batches complete · 4 packs", "2 of 2 (½)", "Main", 500m),
            ("Pandesal Dough · 1½ batches complete · 4 packs", "2 of 2 (½)", "Wet", 300m),
            ("Ube Filling · 1 batch complete · 1 pack", "1 of 1", "Main", 300m));
        viewModel.Summary.Should().Be("5 on hand · 0 expired · 0 due soon");
    }

    [Fact]
    public async Task A_pack_on_hand_is_marked_due_soon_in_its_last_two_hours_and_expired_after()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();

        _clock.Advance(TimeSpan.FromHours(10));
        await viewModel.LoadCommand.Execute();
        Row(viewModel, "Pandesal Dough", 1, "Wet").Should().Match<PackRow>(p => p.Urgency == PackUrgency.DueSoon && p.UrgencyText == "Due soon");
        Row(viewModel, "Pandesal Dough", 1, "Main").Should().Match<PackRow>(p => p.Urgency == PackUrgency.None && p.UseByText == "Keeps");

        _clock.Advance(TimeSpan.FromHours(2));
        await viewModel.LoadCommand.Execute();
        Row(viewModel, "Pandesal Dough", 1, "Wet").UrgencyText.Should().Be("Expired");
        viewModel.Summary.Should().Be("5 on hand · 2 expired · 0 due soon");
    }

    [Fact]
    public async Task Use_marks_a_pack_used_the_batch_no_longer_complete_and_Undo_puts_it_back()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        var wet = Row(viewModel, "Pandesal Dough", 1, "Wet");

        viewModel.SelectedPack = wet;
        await viewModel.UseCommand.Execute();

        viewModel.SuccessMessage.Should().Be($"#{wet.Id} was used. Undo puts it back.");
        viewModel.Packs.Should().NotContain(p => p.Id == wet.Id);
        viewModel.Packs.First().Mix.Title.Should().Be("Pandesal Dough · ½ batch complete · 3 packs");
        (await Repository().GetAsync(PackStatus.Used, Cancellation)).Single().Should().Match<Pack>(p => p.Id == wet.Id && p.ClosedAt == _clock.Now);

        await viewModel.UndoCommand.Execute();

        viewModel.SuccessMessage.Should().Be($"#{wet.Id} is on hand again.");
        viewModel.Packs.Should().HaveCount(5);
        (await viewModel.UndoCommand.CanExecute.FirstAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Use_Batch_uses_every_pack_of_the_batch_still_on_hand()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        var main = Row(viewModel, "Pandesal Dough", 1, "Main");
        var wet = Row(viewModel, "Pandesal Dough", 1, "Wet");

        viewModel.SelectedPack = main;
        await viewModel.UseBatchCommand.Execute();

        viewModel.SuccessMessage.Should().Be($"Batch 1 of Pandesal Dough was used: #{main.Id}, #{wet.Id}. Undo puts them back.");
        (await Repository().GetAsync(PackStatus.Used, Cancellation)).Select(p => p.Id).Should().BeEquivalentTo([main.Id, wet.Id]);
        viewModel.Packs.Should().HaveCount(3);

        await viewModel.UndoCommand.Execute();
        viewModel.SuccessMessage.Should().Be($"#{main.Id}, #{wet.Id} are on hand again.");
        viewModel.Packs.Should().HaveCount(5);
    }

    [Fact]
    public async Task Discard_needs_a_reason_and_keeps_it_and_Put_Back_returns_the_pack()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        var filling = Row(viewModel, "Ube Filling", 1, "Main");
        viewModel.SelectedPack = filling;

        await viewModel.DiscardCommand.Execute();
        viewModel.ErrorMessage.Should().Be("Say why the pack is being thrown away.");

        viewModel.DiscardReason = "  dropped ";
        await viewModel.DiscardCommand.Execute();
        viewModel.SuccessMessage.Should().Be($"#{filling.Id} was thrown away. Undo puts it back.");
        viewModel.DiscardReason.Should().BeEmpty();

        viewModel.SelectedStatus = viewModel.Statuses.Single(s => s.Status == PackStatus.Discarded);
        await WaitUntilAsync(() => viewModel.Packs.Count == 1);
        var thrown = viewModel.Packs.Single();
        thrown.StatusText.Should().EndWith(": dropped").And.StartWith("Thrown away ");

        viewModel.SelectedPack = thrown;
        await viewModel.PutBackCommand.Execute();
        viewModel.SuccessMessage.Should().Be($"#{filling.Id} is on hand again.");
        viewModel.Packs.Should().BeEmpty();
        (await Repository().GetAsync(PackStatus.OnHand, Cancellation)).Should().HaveCount(5);
    }

    [Fact]
    public async Task A_change_made_on_another_PC_since_the_list_was_read_is_refused()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        var filling = Row(viewModel, "Ube Filling", 1, "Main");

        // Another PC uses the pack after this list was read.
        await Repository().SetStatusAsync(filling.Id, filling.Version, PackStatus.Used, null, Cancellation);
        viewModel.SelectedPack = filling;
        viewModel.DiscardReason = "dropped";
        await viewModel.DiscardCommand.Execute();

        viewModel.ErrorMessage.Should().Be(PackRepository.ChangedElsewhereText);
        (await Repository().GetAsync(PackStatus.Used, Cancellation)).Single().DiscardReason.Should().BeNull();
        viewModel.Packs.Should().NotContain(p => p.Id == filling.Id, "the list is read again, so it shows the other PC's change");
    }

    [Fact]
    public async Task A_pack_picked_shows_what_it_was_weighed_with()
    {
        await AddPacksAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.SelectedPack = Row(viewModel, "Pandesal Dough", 2, "Main");

        await WaitUntilAsync(() => viewModel.Lines.Count == 1);
        viewModel.Lines.Single().Should().Match<PackLine>(l => l.IngredientName == "Flour" && l.Grams == 500m);
    }
}
