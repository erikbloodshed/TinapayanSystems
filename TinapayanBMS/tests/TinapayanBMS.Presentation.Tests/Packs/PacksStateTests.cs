using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Packs;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Packs;

/// <summary>
/// The Packs screen against a real database: the packs on hand by mix, the expired and the due soon, complete batches,
/// and a pack used, thrown away and put back, and a change refused when another PC made one first, as the WPF app's
/// Packs screen had them (its PacksViewModelTests, ported); and a pack opened by its address, as Find opens it.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PacksStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);
    private static readonly WeighLine Flour = new(1, "Flour", 1000m);
    private static readonly WeighLine Water = new(2, "Water", 600m);
    private static readonly WeighLine Sugar = new(3, "Sugar", 300m);

    private readonly TestClock _clock = new(Weighed.AddHours(1));

    [Test]
    public Task The_packs_on_hand_are_listed_by_mix_with_their_complete_batches() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = await LoadedScreenAsync();

        screen.ErrorMessage.Should().BeNull();
        screen.Sections.Select(s => s.Title).Should().Equal(
            "Pandesal Dough · 1½ batches complete · 4 packs",
            "Ube Filling · 1 batch complete · 1 pack");
        screen.Packs.Select(p => (p.BatchText, p.Group, p.Grams)).Should().Equal(
            ("1 of 2", "Main", 1000m),
            ("1 of 2", "Wet", 600m),
            ("2 of 2 (½)", "Main", 500m),
            ("2 of 2 (½)", "Wet", 300m),
            ("1 of 1", "Main", 300m));
        screen.Summary.Should().Be("5 on hand · 0 expired · 0 due soon");
    });

    [Test]
    public Task A_pack_on_hand_is_marked_due_soon_in_its_last_two_hours_and_expired_after() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = CreateScreen();

        _clock.Advance(TimeSpan.FromHours(10));
        await screen.LoadCommand.ExecuteAsync();
        Row(screen, "Pandesal Dough", 1, "Wet").Should().Match<PackRow>(p => p.Urgency == PackUrgency.DueSoon && p.UrgencyText == "Due soon");
        Row(screen, "Pandesal Dough", 1, "Main").Should().Match<PackRow>(p => p.Urgency == PackUrgency.None && p.UseByText == "Keeps");

        _clock.Advance(TimeSpan.FromHours(2));
        await screen.LoadCommand.ExecuteAsync();
        Row(screen, "Pandesal Dough", 1, "Wet").UrgencyText.Should().Be("Expired");
        screen.Summary.Should().Be("5 on hand · 2 expired · 0 due soon");
    });

    [Test]
    public Task Use_marks_a_pack_used_the_batch_no_longer_complete_and_Undo_puts_it_back() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = await LoadedScreenAsync();
        var wet = Row(screen, "Pandesal Dough", 1, "Wet");

        await PickAsync(screen, wet);
        await screen.UseCommand.ExecuteAsync();

        screen.SuccessMessage.Should().Be($"#{wet.Id} was used. Undo restores it.");
        screen.Packs.Should().NotContain(p => p.Id == wet.Id);
        screen.Sections[0].Title.Should().Be("Pandesal Dough · ½ batch complete · 3 packs");
        (await Repository().GetAsync(PackStatus.Used, Cancellation)).Single().Should().Match<Pack>(p => p.Id == wet.Id && p.ClosedAt == _clock.Now);

        await screen.UndoCommand.ExecuteAsync();
        screen.SuccessMessage.Should().Be($"#{wet.Id} is on hand again.");
        screen.Packs.Should().HaveCount(5);
        screen.UndoCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task Use_Batch_uses_every_pack_of_the_batch_still_on_hand() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = await LoadedScreenAsync();
        var main = Row(screen, "Pandesal Dough", 1, "Main");
        var wet = Row(screen, "Pandesal Dough", 1, "Wet");

        await PickAsync(screen, main);
        await screen.UseBatchCommand.ExecuteAsync();

        screen.SuccessMessage.Should().Be($"Batch 1 of Pandesal Dough was used: #{main.Id}, #{wet.Id}. Undo restores them.");
        (await Repository().GetAsync(PackStatus.Used, Cancellation)).Select(p => p.Id).Should().BeEquivalentTo([main.Id, wet.Id]);
        screen.Packs.Should().HaveCount(3);

        await screen.UndoCommand.ExecuteAsync();
        screen.SuccessMessage.Should().Be($"#{main.Id}, #{wet.Id} are on hand again.");
        screen.Packs.Should().HaveCount(5);
    });

    [Test]
    public Task Discard_needs_a_reason_and_keeps_it_and_Put_Back_returns_the_pack() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = await LoadedScreenAsync();
        var filling = Row(screen, "Ube Filling", 1, "Main");

        await PickAsync(screen, filling);
        await screen.DiscardCommand.ExecuteAsync();
        screen.ErrorMessage.Should().Be("Specify why the pack is being discarded.");
        screen.DiscardReason = "  dropped ";
        await screen.DiscardCommand.ExecuteAsync();
        screen.SuccessMessage.Should().Be($"#{filling.Id} was discarded. Undo restores it.");
        screen.DiscardReason.Should().BeEmpty();

        screen.ShowStatus(screen.Statuses.Single(s => s.Status == PackStatus.Discarded));
        await Settle.UntilAsync(screen, () => screen.Packs.Count == 1);
        var thrown = screen.Packs.Single();
        thrown.StatusText.Should().EndWith(": dropped").And.StartWith("Discarded ");
        await PickAsync(screen, thrown);
        await screen.PutBackCommand.ExecuteAsync();

        screen.SuccessMessage.Should().Be($"#{filling.Id} is on hand again.");
        screen.Packs.Should().BeEmpty();
        (await Repository().GetAsync(PackStatus.OnHand, Cancellation)).Should().HaveCount(5);
    });

    [Test]
    public Task A_change_made_on_another_PC_since_the_list_was_read_is_refused() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = await LoadedScreenAsync();
        var filling = Row(screen, "Ube Filling", 1, "Main");

        // Another PC uses the pack after this list was read.
        await Repository().SetStatusAsync(filling.Id, filling.Version, PackStatus.Used, null, Cancellation);
        await PickAsync(screen, filling);
        screen.DiscardReason = "dropped";
        await screen.DiscardCommand.ExecuteAsync();

        screen.ErrorMessage.Should().Be(PackRepository.ChangedElsewhereText);
        (await Repository().GetAsync(PackStatus.Used, Cancellation)).Single().DiscardReason.Should().BeNull();
        screen.Packs.Should().NotContain(p => p.Id == filling.Id, "the list is read again, so it shows the other computer's change");
    });

    [Test]
    public Task A_pack_picked_shows_what_it_was_weighed_with() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var screen = await LoadedScreenAsync();

        await PickAsync(screen, Row(screen, "Pandesal Dough", 2, "Main"));

        screen.Lines.Single().Should().Match<PackLine>(l => l.IngredientName == "Flour" && l.Grams == 500m);
    });

    [Test]
    public Task A_pack_opened_by_its_address_is_picked_and_one_the_status_hides_shows_with_every_pack() => UiThread.RunAsync(async () =>
    {
        await AddPacksAsync();
        var used = (await Repository().GetAsync(PackStatus.OnHand, Cancellation)).First(p => p.MixName == "Ube Filling");
        await Repository().SetStatusAsync(used.Id, used.Version, PackStatus.Used, null, Cancellation);
        var screen = CreateScreen();

        screen.OpenRecordOnLoad(used.Id);
        await screen.LoadCommand.ExecuteAsync();

        screen.SelectedStatus.Status.Should().BeNull("a used pack shows with every pack");
        screen.SelectedPack!.Id.Should().Be(used.Id);
        screen.Lines.Should().ContainSingle();

        var onHand = screen.Packs.First(p => p.IsOnHand);
        screen.OpenRecord(onHand.Id);
        await Settle.UntilAsync(screen, () => screen.SelectedPack?.Id == onHand.Id);
    });

    [Test]
    public Task A_pack_on_hand_says_when_its_mix_changed_in_rms_since_it_was_weighed() => UiThread.RunAsync(async () =>
    {
        var rms = new FakeRmsRecipeSource();
        rms.Mixes[10] = new(new(10, "Pandesal Dough", 1, "Dough", 1, 1600m, null), [new(1, "Flour", 1000m, true), new(2, "Water", 600m, false)]);
        await SyncAsync(rms);
        await AddPacksAsync();
        await using (var dbContext = CreateDbContext())
        {
            foreach (var pack in dbContext.Packs)
            {
                pack.RecipeFingerprint = MixFingerprints.Of([(1, 1000m), (2, 600m)]);
            }

            await dbContext.SaveChangesAsync(Cancellation);
        }

        var screen = await LoadedScreenAsync();
        await PickAsync(screen, Row(screen, "Pandesal Dough", 1, "Main"));
        screen.MixChangeNote.Should().BeNull("the copy's recipe is the one it was weighed to");
        await PickAsync(screen, Row(screen, "Ube Filling", 1, "Main"));
        screen.MixChangeNote.Should().Be("Its mix is no longer in TinapayanRMS.");

        rms.Mixes[10] = rms.Mixes[10] with { Lines = [new(1, "Flour", 1000m, true), new(2, "Water", 650m, false)] };
        await SyncAsync(rms);
        await screen.LoadCommand.ExecuteAsync();
        await PickAsync(screen, Row(screen, "Pandesal Dough", 1, "Main"));

        screen.MixChangeNote.Should().StartWith("Its mix has changed in TinapayanRMS since it was weighed");
    });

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

    private PacksState CreateScreen() => new(Repository(), new RecipeCopyRepository(CreateDbContextFactory()), _clock, new LoggerConfiguration().CreateLogger());

    private async Task<PacksState> LoadedScreenAsync()
    {
        var screen = CreateScreen();
        await screen.LoadCommand.ExecuteAsync();
        return screen;
    }

    /// <summary>Picks the pack as a click would, and waits for its lines to be read.</summary>
    private static Task PickAsync(PacksState screen, PackRow pack) =>
        Settle.PickAsync(screen, () => screen.Pick(pack), () => screen.SelectedPack?.Id == pack.Id && screen.Lines.Count > 0);

    private static PackRow Row(PacksState screen, string mix, int batch, string group) =>
        screen.Packs.Single(p => p.MixName == mix && p.Pack.BatchNumber == batch && p.Group == group);
}
