using System.Globalization;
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
/// Batches' Saved tab over batches read from memory: a saved batch shown and laid out, a new one picked, ticked and saved,
/// a use another batch holds, a member that no longer uses the recipe, the question over unsaved changes, Delete, a save
/// refused as saved since, and the kit sheet.
/// </summary>
public class SavedBatchesStateTests
{
    private static readonly Kit Dry = new() { Id = 1, Name = "Dry", SortOrder = 1 };
    private static readonly Kit Wet = new() { Id = 2, Name = "Wet", SortOrder = 2 };

    private const int SweetDoughId = 10;

    private static readonly BatchSource Dough = new(
        SweetDoughId,
        "Sweet Dough",
        "Dough",
        1,
        [new("Flour", 600m, Dry.Id, 1), new("Milk", 300m, Wet.Id, 2), new("Yeast", 10m, null, 3)]);

    private static readonly BatchMember Pandesal = new(new RecordRef(RecordKind.Products, 1), "Pandesal");
    private static readonly BatchMember UbePandesal = new(new RecordRef(RecordKind.Products, 2), "Ube Pandesal");
    private static readonly BatchMember UbeRoll = new(new RecordRef(RecordKind.Products, 3), "Ube Roll");
    private static readonly BatchMember Ensaymada = new(new RecordRef(RecordKind.Products, 4), "Ensaymada");

    private static BatchUse UseOf(BatchMember member, params BatchLine[] extras) =>
        new(member.Name, SweetDoughId, extras) { Owner = member.Owner };

    private static readonly IReadOnlyList<BatchUse> Uses =
    [
        UseOf(Pandesal),
        UseOf(UbePandesal, new BatchLine("Ube Flavour", 20m, Wet.Id, 4)),
        UseOf(UbeRoll, new BatchLine("Ube Flavour", 25m, Dry.Id, 4)),
    ];

    private static SavedBatch Morning(decimal multiplier = 2m, DateTime? updatedAt = null, params BatchMember[] members) =>
        new(7, "Morning Dough", Dough, multiplier, updatedAt ?? new DateTime(2026, 12, 7, 6, 0, 0), members.Length > 0 ? members : [Pandesal, UbePandesal]);

    /// <summary>What the Saved tab reads with <paramref name="batches"/> saved: each use held by the batch that names it.</summary>
    private static ProductionBatchesRead ReadOf(params SavedBatch[] batches) => new(
        batches,
        [
            new BatchRecipe(
                Dough,
                [
                    .. new[] { Pandesal, UbePandesal, UbeRoll }.Select(m => batches.FirstOrDefault(b => b.Members.Contains(m)) is { } held
                        ? new RecipeUse(m, held.Id, held.Name)
                        : new RecipeUse(m, null, null)),
                ]),
        ],
        Uses,
        [Dry, Wet]);

    private static (SavedBatchesState State, InMemoryBatches Queries, RecordingEditor Editor) CreateState(params SavedBatch[] batches)
    {
        var queries = new InMemoryBatches { Read = ReadOf(batches) };
        var editor = new RecordingEditor();
        return (new SavedBatchesState(queries, editor, new LoggerConfiguration().CreateLogger()), queries, editor);
    }

    private static List<string> Kits(SavedBatchesState state) =>
        [.. state.Layout!.Kits.Select(k => $"{state.KitNameOf(k.Kit)}: {string.Join(", ", k.Lines.Select(l => $"{l.Line.Name} {l.Total:0.#}"))}")];

    private static string Text(ProductionBatchDraft d) =>
        $"{d.Id} {d.Name} of {d.SubRecipeId} × {d.Multiplier:0.##}: {string.Join(", ", d.Members.Select(m => $"{m.Kind} {m.Id}"))}, opened as {d.OpenedSavedAt:o}";

    private static List<string> Choices(SavedBatchesState state) =>
        [.. state.MemberChoices.Select(c => $"{c.Member.Name}{(c.IsTicked ? " ticked" : "")}{(c.HeldBy is { } by ? $" in {by}" : "")}{(c.IsStale ? " stale" : "")}")];

    [Test]
    public Task A_load_shows_the_first_saved_batch_laid_out_for_its_multiplier() => UiThread.RunAsync(async () =>
    {
        var (state, _, _) = CreateState(Morning());

        await state.LoadCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Batches.Select(b => b.Name).Should().Equal("Morning Dough");
        state.IsNew.Should().BeFalse();
        state.Name.Should().Be("Morning Dough");
        state.RecipeName.Should().Be("Sweet Dough");
        state.Multiplier.Should().Be(2m);
        Choices(state).Should().Equal("Pandesal ticked", "Ube Pandesal ticked", "Ube Roll");
        Kits(state).Should().Equal("Dry: Flour 1200", "Wet: Milk 600", "Sweet Dough: Yeast 20");
        state.Layout!.RecipeWeight.Should().Be(910m);
        state.Layout.Shares.Select(s => $"{s.Name}: {string.Join(", ", s.Extras.Select(e => $"{e.Name} {e.Grams:0.#}"))}")
            .Should().Equal("Pandesal: ", "Ube Pandesal: Ube Flavour 20");
        state.HasUnsavedChanges.Should().BeFalse();
        state.SaveCommand.CanExecute().Should().BeFalse();
        state.DeleteCommand.CanExecute().Should().BeTrue();

        state.BatchCount = 1.5m;
        Kits(state).Should().Equal("Dry: Flour 1800", "Wet: Milk 900", "Sweet Dough: Yeast 30");
        state.HasUnsavedChanges.Should().BeFalse("the number of batches is never saved");
        state.BatchCount = 0m;
        state.Layout.Should().BeNull();
        state.PrintCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task A_new_batch_takes_its_recipe_s_name_its_ticks_and_is_shown_as_saved() => UiThread.RunAsync(async () =>
    {
        var (state, queries, editor) = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.IsNew.Should().BeTrue("there's no saved batch to show");
        state.DeleteCommand.CanExecute().Should().BeFalse();
        state.SaveCommand.CanExecute().Should().BeFalse("a blank batch has nothing to save");

        state.PickRecipe(state.Recipes.Single());
        state.Tick(UbeRoll.Owner, true);
        state.Tick(Pandesal.Owner, true);
        state.Multiplier = 2.5m;

        state.Name.Should().Be("Sweet Dough", "an empty name takes the recipe's");
        Choices(state).Should().Equal("Pandesal ticked", "Ube Pandesal", "Ube Roll ticked");
        state.SaveCommand.CanExecute().Should().BeTrue();
        var saved = new SavedBatch(8, "Sweet Dough", Dough, 2.5m, DateTime.Now, [Pandesal, UbeRoll]);
        editor.Saved = () => queries.Read = ReadOf(saved);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        editor.Drafts.Select(Text).Should().Equal("0 Sweet Dough of 10 × 2.5: Products 1, Products 3, opened as ");
        state.SuccessMessage.Should().Be("Sweet Dough was saved.");
        state.SelectedBatch.Should().BeSameAs(state.Batches.Single());
        state.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task A_saved_batch_s_save_is_checked_against_when_it_was_read_and_its_recipe_can_t_change() => UiThread.RunAsync(async () =>
    {
        var readAt = new DateTime(2026, 12, 7, 6, 0, 0);
        var (state, _, editor) = CreateState(Morning(updatedAt: readAt));
        await state.LoadCommand.ExecuteAsync();

        state.PickRecipe(null);
        state.Name = "Early Dough";
        state.Tick(UbePandesal.Owner, false);

        await state.SaveCommand.ExecuteAsync();

        state.RecipeName.Should().Be("Sweet Dough");
        editor.Drafts.Select(Text).Should().Equal($"7 Early Dough of 10 × 2: Products 1, opened as {readAt:o}");
    });

    [Test]
    public Task A_use_another_batch_holds_says_which_and_can_t_be_ticked() => UiThread.RunAsync(async () =>
    {
        var (state, _, _) = CreateState(Morning());
        await state.LoadCommand.ExecuteAsync();
        await state.NewCommand.ExecuteAsync();

        state.PickRecipe(state.Recipes.Single());
        state.Tick(Pandesal.Owner, true);
        state.Tick(UbeRoll.Owner, true);

        Choices(state).Should().Equal("Pandesal in Morning Dough", "Ube Pandesal in Morning Dough", "Ube Roll ticked");
    });

    [Test]
    public Task A_member_that_no_longer_uses_the_recipe_is_listed_ticked_and_stale_and_unticking_it_is_a_change() => UiThread.RunAsync(async () =>
    {
        var (state, _, _) = CreateState(Morning(2m, null, Pandesal, Ensaymada));

        await state.LoadCommand.ExecuteAsync();

        Choices(state).Should().Equal("Pandesal ticked", "Ube Pandesal", "Ube Roll", "Ensaymada ticked stale");
        state.Layout!.Stale.Select(s => s.Name).Should().Equal("Ensaymada");
        state.Tick(Ensaymada.Owner, false);
        Choices(state).Should().Equal("Pandesal ticked", "Ube Pandesal", "Ube Roll");
        state.HasUnsavedChanges.Should().BeTrue();
    });

    [Test]
    public Task Another_batch_or_New_over_unsaved_changes_asks_first() => UiThread.RunAsync(async () =>
    {
        var evening = new SavedBatch(9, "Evening Dough", Dough, 1m, DateTime.Now, [UbeRoll]);
        var (state, _, editor) = CreateState(Morning(), evening);
        await state.LoadCommand.ExecuteAsync();
        var answer = UnsavedChangesAnswer.Cancel;
        List<string> asked = [];
        using var handler = state.ConfirmUnsavedChanges.RegisterHandler(question =>
        {
            asked.Add(question.Input);
            question.SetOutput(answer);
        });
        state.Multiplier = 3m;

        await state.PickAsync(state.Batches[1]);
        state.SelectedBatch!.Name.Should().Be("Morning Dough", "Cancel stays");
        state.Multiplier.Should().Be(3m);

        answer = UnsavedChangesAnswer.DontSave;
        await state.PickAsync(state.Batches[1]);
        state.SelectedBatch!.Name.Should().Be("Evening Dough");
        state.HasUnsavedChanges.Should().BeFalse();

        await state.NewCommand.ExecuteAsync();
        state.IsNew.Should().BeTrue("Evening Dough had no changes, so nothing was asked");
        asked.Should().HaveCount(2);
        asked[0].Should().StartWith("Save the changes to Morning Dough?");
        editor.Drafts.Should().BeEmpty();
    });

    [Test]
    public Task A_load_keeps_what_s_typed_and_takes_a_saved_batch_as_read_again_when_nothing_is() => UiThread.RunAsync(async () =>
    {
        var (state, queries, _) = CreateState(Morning());
        await state.LoadCommand.ExecuteAsync();

        queries.Read = ReadOf(Morning(4m));
        await state.LoadCommand.ExecuteAsync();
        state.Multiplier.Should().Be(4m, "nothing was typed, so the batch shows as it is now");

        state.Name = "Morning Dough 2";
        queries.Read = ReadOf(Morning(5m));
        await state.LoadCommand.ExecuteAsync();
        state.Name.Should().Be("Morning Dough 2");
        state.Multiplier.Should().Be(4m);
    });

    [Test]
    public Task Delete_asks_and_shows_the_first_batch_left() => UiThread.RunAsync(async () =>
    {
        var (state, queries, editor) = CreateState(Morning());
        await state.LoadCommand.ExecuteAsync();
        var answer = false;
        using var handler = state.ConfirmDelete.RegisterHandler(question => question.SetOutput(answer));

        await state.DeleteCommand.ExecuteAsync();
        editor.Deleted.Should().BeEmpty("No deletes nothing");

        answer = true;
        editor.Saved = () => queries.Read = ReadOf();
        await state.DeleteCommand.ExecuteAsync();

        editor.Deleted.Should().Equal(7);
        state.SuccessMessage.Should().Be("Morning Dough was deleted.");
        state.Batches.Should().BeEmpty();
        state.IsNew.Should().BeTrue();
    });

    [Test]
    public Task A_save_refused_as_saved_since_shows_the_batch_as_it_is_now() => UiThread.RunAsync(async () =>
    {
        var (state, queries, editor) = CreateState(Morning());
        await state.LoadCommand.ExecuteAsync();
        state.Multiplier = 3m;
        var now = new DateTime(2026, 12, 7, 7, 0, 0);
        queries.Read = ReadOf(Morning(4m, now));
        editor.Refusal = new SavedSinceException("Morning Dough was saved after this tab read it.");

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("Morning Dough was saved after this tab read it.");
        state.Multiplier.Should().Be(4m);
        state.SelectedBatch!.UpdatedAt.Should().Be(now, "the next Save is checked against what's shown");
        state.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task Print_Kit_Sheet_hands_the_base_s_kits_and_each_share_s_extras() => UiThread.RunAsync(async () =>
    {
        var (state, _, _) = CreateState(Morning());
        await state.LoadCommand.ExecuteAsync();
        state.BatchCount = 3m;
        TablePrintout? printed = null;
        using var handler = state.ShowPrint.RegisterHandler(interaction =>
        {
            printed = interaction.Input;
            interaction.SetOutput(System.Reactive.Unit.Default);
        });

        await state.PrintCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        printed!.Title.Should().Be("Morning Dough × 3");
        printed.Tables.Select(t => t.Heading).Should().Equal("Dry", "Wet", "Sweet Dough", $"Ube Pandesal: per {910m.ToString("N1", CultureInfo.CurrentCulture)} g of Sweet Dough taken");
    });

    [Test]
    public Task A_name_typed_picks_the_batch_it_names_best() => UiThread.RunAsync(async () =>
    {
        var evening = new SavedBatch(9, "Evening Dough", Dough, 1m, DateTime.Now, [UbeRoll]);
        var (state, _, _) = CreateState(Morning(), evening);
        await state.LoadCommand.ExecuteAsync();

        state.OpenByName("eve").Should().BeTrue();
        await Settle.UntilAsync(state, () => state.SelectedBatch?.Name == "Evening Dough");
        state.OpenByName("noon").Should().BeFalse();
    });

    [Test]
    public Task The_window_s_closing_asks_about_it_as_a_form() => UiThread.RunAsync(async () =>
    {
        var (state, _, _) = CreateState(Morning());
        await state.LoadCommand.ExecuteAsync();
        IOpenForms forms = state;

        forms.OpenForms.Should().Equal(state);
        forms.Kind.Should().Be(RecordKind.ProductionBatches);
    });

    private sealed class InMemoryBatches : IProductionBatchQueries
    {
        public required ProductionBatchesRead Read { get; set; }

        public Task<ProductionBatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read);
    }

    /// <summary>Each draft saved and id deleted, and what a save or delete changes in what's read next.</summary>
    private sealed class RecordingEditor : IProductionBatchEditor
    {
        public List<ProductionBatchDraft> Drafts { get; } = [];

        public List<int> Deleted { get; } = [];

        public Action? Saved { get; set; }

        public Exception? Refusal { get; set; }

        public Task<int> SaveAsync(ProductionBatchDraft draft, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
            {
                return Task.FromException<int>(Refusal);
            }

            Drafts.Add(draft);
            Saved?.Invoke();
            return Task.FromResult(draft.Id == 0 ? 8 : draft.Id);
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            Deleted.Add(id);
            Saved?.Invoke();
            return Task.CompletedTask;
        }
    }
}
