using System.ComponentModel;
using AwesomeAssertions;
using Serilog;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Batches;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Shared;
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

    private const int SweetDoughId = 10;

    /// <summary>Sweet Dough's line, as Batches reads it: one of the sub-recipe's own.</summary>
    private static BatchLine DoughLine(string name, decimal grams, int? kitId, int itemId, int position) => new(name, grams, kitId, itemId)
    {
        Targets = [new KitTarget(KitTargetKind.SubRecipeLine, SweetDoughId, position, itemId, kitId, [new RecordRef(RecordKind.SubRecipes, SweetDoughId)])],
    };

    private static BatchSource Dough(int? yeastKitId = null) =>
        new(SweetDoughId, "Sweet Dough", "Dough", 1, [DoughLine("Flour", 600m, Dry.Id, 1, 0), DoughLine("Milk", 300m, Wet.Id, 2, 1), DoughLine("Yeast", 10m, yeastKitId, 3, 2)]);

    private static Batch Plain(int? yeastKitId = null) => new("10|", Dough(yeastKitId), "Sweet Dough", ["Ensaymada", "Pandesal"], Dough(yeastKitId).Lines, 0);

    /// <summary>The Ube batch, its add-in put in Wet by Ube Bun and Ube Pandesal and in Dry by Ube Roll (products 1 to 3), or all in <paramref name="ubeKitId"/>.</summary>
    private static Batch Ube(int? ubeKitId = null)
    {
        (string UsedBy, int? KitId)[] picks = ubeKitId is { } all
            ? [("Ube Pandesal", all), ("Ube Roll", all), ("Ube Bun", all)]
            : [("Ube Pandesal", Wet.Id), ("Ube Roll", Dry.Id), ("Ube Bun", Wet.Id)];
        BatchLine ube = new("Ube Flavour", 20m, ubeKitId ?? Wet.Id, 4)
        {
            Targets = [.. picks.Select((p, i) => new KitTarget(KitTargetKind.ProductAddIn, 100 + i, 0, 4, p.KitId, [new RecordRef(RecordKind.Products, i + 1)]))],
        };
        return new("10|i4=20", Dough(), "Sweet Dough + Ube Flavour", ["Ube Bun", "Ube Pandesal", "Ube Roll"], [.. Dough().Lines, ube], 1)
        {
            Conflicts = ubeKitId is null ? [new KitConflict("Ube Flavour", Wet.Id, picks)] : [],
        };
    }

    private static (BatchesState State, InMemoryBatches Queries) CreateState(params Batch[] batches)
    {
        var (state, queries, _, _) = CreateEditingState(batches);
        return (state, queries);
    }

    private static (BatchesState State, InMemoryBatches Queries, RecordingEditor Editor, List<OpenView> Views) CreateEditingState(params Batch[] batches)
    {
        var queries = new InMemoryBatches { Read = new BatchesRead(batches, [Dry, Wet]) };
        var editor = new RecordingEditor();
        List<OpenView> views = [new(RecordKind.Products), new(RecordKind.SubRecipes), new(RecordKind.RawMaterials)];
        return (new BatchesState(queries, editor, views, new LoggerConfiguration().CreateLogger()), queries, editor, views);
    }

    /// <summary>The line of the batch picked named <paramref name="name"/>.</summary>
    private static BatchLine LineOf(BatchesState state, string name) => state.SelectedBatch!.Lines.Single(l => l.Name == name);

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

    [Test]
    public Task A_kit_picked_for_a_sub_recipe_s_line_is_saved_at_once_and_says_it_moved_in_each_of_its_batches() => UiThread.RunAsync(async () =>
    {
        var (state, queries, editor, _) = CreateEditingState(Plain(), Ube());
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBatch = state.Batches[1];
        editor.Saved = () => queries.Read = new BatchesRead([Plain(Dry.Id), Ube()], [Dry, Wet]);

        await state.MoveAsync([LineOf(state, "Yeast")], Dry);

        state.ErrorMessage.Should().BeNull("a sub-recipe's line asks nothing: it's one record's, as on Sub-Recipes");
        editor.Moves.Should().Equal("Yeast to 1");
        state.SuccessMessage.Should().Be("Yeast moved from Sweet Dough's own kit to Dry, in Sweet Dough's 2 batches.");
        state.LastMoved.Select(l => l.Name).Should().Equal(["Yeast"], "the page puts the cursor back on it");
        state.SelectedBatch.Should().BeSameAs(state.Batches[1], "the batch picked stays, read again");
    });

    [Test]
    public Task A_line_every_product_of_the_batch_puts_in_asks_first_and_moves_for_all_of_them() => UiThread.RunAsync(async () =>
    {
        var (state, queries, editor, _) = CreateEditingState(Ube());
        await state.LoadCommand.ExecuteAsync();
        var answer = false;
        List<string> asked = [];
        using var handler = state.ConfirmDelete.RegisterHandler(question =>
        {
            asked.Add(question.Input);
            question.SetOutput(answer);
        });

        await state.MoveAsync([LineOf(state, "Ube Flavour")], Wet);
        editor.Moves.Should().BeEmpty("No moves nothing");
        state.SuccessMessage.Should().BeNull();

        answer = true;
        editor.Saved = () => queries.Read = new BatchesRead([Ube(Wet.Id)], [Dry, Wet]);
        await state.MoveAsync([LineOf(state, "Ube Flavour")], Wet);

        asked.Should().Equal(
            "Put Ube Flavour in Wet for Ube Bun, Ube Pandesal and Ube Roll?",
            "Put Ube Flavour in Wet for Ube Bun, Ube Pandesal and Ube Roll?");
        editor.Moves.Should().Equal(["Ube Flavour to 2"], "the kit most picked still moves the product that picked another");
        state.SuccessMessage.Should().Be("Ube Flavour moved to Wet for Ube Bun, Ube Pandesal and Ube Roll.");
        state.Warnings.Should().BeEmpty("they all picked the same kit now");
    });

    [Test]
    public Task A_line_in_the_kit_already_moves_nothing() => UiThread.RunAsync(async () =>
    {
        var (state, _, editor, _) = CreateEditingState(Ube(Wet.Id));
        await state.LoadCommand.ExecuteAsync();

        await state.MoveAsync([LineOf(state, "Flour")], Dry);
        await state.MoveAsync([LineOf(state, "Ube Flavour")], Wet);
        state.SuccessMessage.Should().BeNull();
        await state.MoveAsync([LineOf(state, "Milk"), LineOf(state, "Flour")], Wet);

        state.ErrorMessage.Should().BeNull("no product's add-in moved, so nothing was asked");
        editor.Moves.Should().Equal(["Flour to 2"], "Milk was in Wet already");
        state.SuccessMessage.Should().Be("Flour moved from Dry to Wet.", "Sweet Dough makes the one batch, so there are no others to say");
    });

    [Test]
    public Task A_move_is_refused_while_a_form_holds_a_record_it_s_part_of_with_unsaved_changes() => UiThread.RunAsync(async () =>
    {
        var (state, _, editor, views) = CreateEditingState(Plain());
        await state.LoadCommand.ExecuteAsync();
        var sweetDough = new OpenForm(SweetDoughId, "Sweet Dough") { HasUnsavedChanges = true };
        views.Single(v => v.Kind == RecordKind.SubRecipes).Forms.Add(sweetDough);
        views.Single(v => v.Kind == RecordKind.Products).Forms.Add(new OpenForm(SweetDoughId, "A product with Sweet Dough's id") { HasUnsavedChanges = true });

        await state.MoveAsync([LineOf(state, "Flour")], Wet);

        state.ErrorMessage.Should().Be("Sweet Dough has changes you haven't saved on Sub-Recipes. Save or undo them there, then move the kit.");
        editor.Moves.Should().BeEmpty();

        sweetDough.HasUnsavedChanges = false;
        await state.MoveAsync([LineOf(state, "Flour")], Wet);

        state.ErrorMessage.Should().BeNull("a form with nothing unsaved takes the new kit as it reads again, and a product is another record");
        editor.Moves.Should().Equal("Flour to 2");
    });

    [Test]
    public Task A_move_refused_over_lines_saved_since_shows_them_as_they_are_now() => UiThread.RunAsync(async () =>
    {
        var (state, queries, editor, _) = CreateEditingState(Plain());
        await state.LoadCommand.ExecuteAsync();
        editor.Refusal = new SavedSinceException("These lines were changed after Batches read them.");
        queries.Read = new BatchesRead([Plain(Wet.Id)], [Dry, Wet]);

        await state.MoveAsync([LineOf(state, "Yeast")], Dry);

        state.ErrorMessage.Should().Be("These lines were changed after Batches read them.");
        state.LastMoved.Should().BeEmpty("nothing moved");
        state.SuccessMessage.Should().BeNull();
        LineOf(state, "Yeast").KitId.Should().Be(Wet.Id, "the screen read them again");
    });

    [Test]
    public Task Lines_ticked_one_by_one_or_by_their_kit_move_together_and_the_ticks_go() => UiThread.RunAsync(async () =>
    {
        var (state, _, editor, _) = CreateEditingState(Ube());
        await state.LoadCommand.ExecuteAsync();
        List<string> asked = [];
        using var handler = state.ConfirmDelete.RegisterHandler(question =>
        {
            asked.Add(question.Input);
            question.SetOutput(true);
        });
        state.MoveCommand.CanExecute().Should().BeFalse("nothing is ticked");

        var wet = state.ScaledKits.Single(k => k.Kit?.Id == Wet.Id);
        state.TickKit(wet, true);
        state.Tick(LineOf(state, "Yeast"), true);
        state.Tick(LineOf(state, "Yeast"), false);
        state.Tick(LineOf(state, "Yeast"), true);

        state.TickedCount.Should().Be(3, "Wet's Milk and Ube Flavour, and Yeast");
        state.IsKitTicked(wet).Should().BeTrue();
        state.IsKitTicked(state.ScaledKits.Single(k => k.Kit?.Id == Dry.Id)).Should().BeFalse();
        state.MoveCommand.CanExecute().Should().BeTrue();

        state.MoveTarget = Dry;
        await state.MoveCommand.ExecuteAsync();

        asked.Should().Equal(["Put Ube Flavour in Dry for Ube Bun, Ube Pandesal and Ube Roll?"], "one question, for the one line the products share");
        editor.Moves.Should().Equal(["Milk, Yeast, Ube Flavour to 1"], "one save, the lines in the batch's order");
        state.SuccessMessage.Should().Be("3 lines moved to Dry for Ube Bun, Ube Pandesal and Ube Roll.", "from two kits, so none is named");
        state.TickedCount.Should().Be(0, "the batch was read again");
        state.MoveCommand.CanExecute().Should().BeFalse();
        state.MoveTarget.Should().BeSameAs(Dry, "the kit stays picked, as read again");
    });

    [Test]
    public Task Ticks_go_with_another_batch_picked_and_a_kit_s_heading_unticks_its_lines() => UiThread.RunAsync(async () =>
    {
        var (state, _) = CreateState(Plain(), Ube());
        await state.LoadCommand.ExecuteAsync();
        var dry = state.ScaledKits.Single(k => k.Kit?.Id == Dry.Id);

        state.TickKit(dry, true);
        state.Tick(LineOf(state, "Milk"), true);
        state.TickKit(dry, false);

        state.TickedCount.Should().Be(1, "only Dry's Flour went");
        state.IsTicked(LineOf(state, "Milk")).Should().BeTrue();

        state.SelectedBatch = state.Batches[1];

        state.TickedCount.Should().Be(0, "a tick is the batch's");
        state.MoveCommand.CanExecute().Should().BeFalse();
    });

    private sealed class InMemoryBatches : IBatchQueries
    {
        public required BatchesRead Read { get; set; }

        public Task<BatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read);
    }

    /// <summary>Each move as "Yeast to 1" (the kit's id, or "own"), and what the save changes in what's read next.</summary>
    private sealed class RecordingEditor : IBatchKitEditor
    {
        public List<string> Moves { get; } = [];

        public Action? Saved { get; set; }

        public Exception? Refusal { get; set; }

        public Task PutInKitAsync(IReadOnlyCollection<BatchLine> lines, int? kitId, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
            {
                return Task.FromException(Refusal);
            }

            Moves.Add($"{string.Join(", ", lines.Select(l => l.Name))} to {(kitId is { } id ? $"{id}" : "own")}");
            Saved?.Invoke();
            return Task.CompletedTask;
        }
    }

    /// <summary>A record view's tabs as Batches asks them: the kind of record they hold, and each form.</summary>
    private sealed class OpenView(RecordKind kind) : IOpenForms
    {
        public RecordKind Kind { get; } = kind;

        public List<OpenForm> Forms { get; } = [];

        public IReadOnlyList<IUnsavedChangesScreen> OpenForms => Forms;
    }

    private sealed class OpenForm(int recordId, string title) : ITabForm
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public int RecordId { get; } = recordId;

        public string TabTitle { get; } = title;

        public bool HasUnsavedChanges { get; set; }

        public void FollowOwnSaveOf(IEnumerable<int> ids) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecordId)));

        public Task<bool> ResolveUnsavedChangesAsync(bool revert) => Task.FromResult(true);
    }
}
