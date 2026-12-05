using AwesomeAssertions;
using Serilog;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Batches;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.UseCases.Batches;

namespace TinapayanRMS.Presentation.Tests.Batches;

/// <summary>
/// The Batches screen's state over batches read from memory: the batch picked kept across loads, its kits for as many
/// batches as typed, its warnings, and the kit sheet it prints.
/// </summary>
public class BatchesStateTests
{
    private static readonly Kit Dry = new() { Id = 1, Name = "Dry", SortOrder = 1 };
    private static readonly Kit Wet = new() { Id = 2, Name = "Wet", SortOrder = 2 };

    private static readonly BatchSource SweetDough = new(10, "Sweet Dough", "Dough", 1, [new("Flour", 600m, Dry.Id, 1), new("Milk", 300m, Wet.Id, 2), new("Yeast", 10m, null, 3)]);

    private static Batch Plain() => new("10|", SweetDough, "Sweet Dough", ["Ensaymada", "Pandesal"], SweetDough.Lines, 0);

    private static Batch Ube() =>
        new("10|i4=20", SweetDough, "Sweet Dough + Ube Flavour", ["Ube Bun", "Ube Pandesal", "Ube Roll"], [.. SweetDough.Lines, new("Ube Flavour", 20m, Wet.Id, 4)], 1)
        {
            Conflicts = [new KitConflict("Ube Flavour", Wet.Id, [("Ube Pandesal", Wet.Id), ("Ube Roll", Dry.Id), ("Ube Bun", Wet.Id)])],
        };

    private static (BatchesState State, InMemoryBatches Queries) CreateState(params Batch[] batches)
    {
        var queries = new InMemoryBatches { Read = new BatchesRead(batches, [Dry, Wet]) };
        return (new BatchesState(queries, new LoggerConfiguration().CreateLogger()), queries);
    }

    private static List<string> Kits(BatchesState state) =>
        [.. state.ScaledKits.Select(k => $"{state.KitNameOf(k)}: {string.Join(", ", k.Lines.Select(l => $"{l.Line.Name} {l.Total:0.#}"))}")];

    [Test]
    public Task A_load_picks_the_first_batch_and_lays_it_out_in_its_kits() => UiThread.RunAsync(async () =>
    {
        var (state, _) = CreateState(Plain(), Ube());

        await state.LoadCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Batches.Select(b => b.Name).Should().Equal("Sweet Dough", "Sweet Dough + Ube Flavour");
        state.SelectedBatch!.Name.Should().Be("Sweet Dough");
        Kits(state).Should().Equal("Dry: Flour 600", "Wet: Milk 300", "Sweet Dough: Yeast 10");
        state.Warnings.Should().BeEmpty();
    });

    [Test]
    public Task The_batch_picked_is_kept_across_loads_by_its_key_and_the_first_is_picked_when_it_s_gone() => UiThread.RunAsync(async () =>
    {
        var (state, queries) = CreateState(Plain(), Ube());
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBatch = state.Batches[1];

        queries.Read = new BatchesRead([Plain(), Ube()], [Dry, Wet]);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBatch.Should().BeSameAs(state.Batches[1], "the batch read again, not the one before");

        queries.Read = new BatchesRead([Plain()], [Dry, Wet]);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBatch!.Name.Should().Be("Sweet Dough");

        queries.Read = new BatchesRead([], [Dry, Wet]);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBatch.Should().BeNull();
        state.ScaledKits.Should().BeEmpty();
        state.PrintCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task The_kits_follow_the_number_of_batches_and_none_or_fewer_shows_none() => UiThread.RunAsync(async () =>
    {
        var (state, _) = CreateState(Plain());
        await state.LoadCommand.ExecuteAsync();
        Kits(state).Should().HaveCount(3, "the screen shows them, so a change to them is said");
        var changes = new List<string?>();
        state.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        state.BatchCount = 2.5m;

        Kits(state).Should().Equal("Dry: Flour 1500", "Wet: Milk 750", "Sweet Dough: Yeast 25");
        changes.Should().Contain(nameof(BatchesState.ScaledKits));
        state.BatchCount = 0m;
        state.ScaledKits.Should().BeEmpty();
        state.PrintCommand.CanExecute().Should().BeFalse();
        state.BatchCount = null;
        state.ScaledKits.Should().BeEmpty();
        state.PrintCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task A_line_its_products_put_in_other_kits_is_a_warning() => UiThread.RunAsync(async () =>
    {
        var (state, _) = CreateState(Ube());
        await state.LoadCommand.ExecuteAsync();

        state.Warnings.Should().Equal("Ube Flavour goes in Wet. Its products picked different kits: Ube Bun and Ube Pandesal Wet, Ube Roll Dry.");
    });

    [Test]
    public Task Print_Kit_Sheet_hands_the_sheet_for_the_batches_typed() => UiThread.RunAsync(async () =>
    {
        var (state, _) = CreateState(Plain(), Ube());
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBatch = state.Batches[1];
        state.BatchCount = 3m;
        TablePrintout? printed = null;
        using var handler = state.ShowPrint.RegisterHandler(interaction =>
        {
            printed = interaction.Input;
            interaction.SetOutput(System.Reactive.Unit.Default);
        });

        await state.PrintCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        printed!.Title.Should().Be("Sweet Dough + Ube Flavour × 3");
        printed.Tables.Select(t => t.Heading).Should().Equal("Dry", "Wet", "Sweet Dough");
    });

    private sealed class InMemoryBatches : IBatchQueries
    {
        public required BatchesRead Read { get; set; }

        public Task<BatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read);
    }
}
