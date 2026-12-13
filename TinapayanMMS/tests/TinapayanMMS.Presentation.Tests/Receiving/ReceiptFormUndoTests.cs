using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Receiving;

/// <summary>
/// A receipt's form and its undo history, by CsCheck's random sequences with no database: lines added, typed into,
/// rejected and taken out, the reference typed, Undo and Redo, kept beside a model of what the history should hold.
/// </summary>
public class ReceiptFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Select(Gen.Int[0, 1], Gen.Int[1, 4]).Select((i, q) => (Step)new AddLine(i, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, q) => (Step)new TypeQuantity(r, q)),
        Gen.Int[0, 3].Select(r => (Step)new SwitchUnit(r)),
        Gen.Int[0, 3].Select(r => (Step)new ToggleRejected(r)),
        Gen.Int[0, 3].Select(r => (Step)new RemoveLine(r)),
        Gen.Int[0, 2].Select(n => (Step)new TypeReference(n)),
        Gen.Const<Step>(new Undo()),
        Gen.Const<Step>(new Redo()));

    [Test]
    public Task The_form_stands_where_its_history_does_and_is_dirty_exactly_when_it_differs_from_what_was_saved() => UiThread.RunAsync(() =>
    {
        Steps.Array[0, 40].Sample(steps =>
        {
            using var view = Opened();
            var form = view.Form!;
            var model = new UndoModel<ReceiptFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
            foreach (var step in steps)
            {
                var before = form.Snapshot();
                switch (step)
                {
                    case Undo:
                        model.Undone(form.TryUndo());
                        break;
                    case Redo:
                        model.Redone(form.TryRedo());
                        break;
                    default:
                        IUndoRecorder recorder = form;
                        recorder.BeginUndoStep();
                        Apply(form, step);
                        recorder.EndUndoStep();
                        model.Edited(before, form.Snapshot());
                        break;
                }

                model.ShouldMatch(form.History, form.Snapshot(), $"after {step}");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    private static void Apply(ReceiptForm form, Step step)
    {
        switch (step)
        {
            case AddLine(var item, var quantity):
                var row = form.NewLine();
                row.Item = form.Choices.Items[item];
                row.Quantity = quantity;
                form.Lines.Add(row);
                break;
            case TypeQuantity(var r, var quantity) when r < form.Lines.Count:
                form.Lines[r].Quantity = quantity == 0 ? null : quantity * 2.5m;
                break;
            case SwitchUnit(var r) when r < form.Lines.Count:
                var line = form.Lines[r];
                line.Unit = form.UnitsFor(line).FirstOrDefault(u => u.Id != line.Unit?.Id) ?? line.Unit;
                break;
            case ToggleRejected(var r) when r < form.Lines.Count:
                form.Lines[r].IsRejected = !form.Lines[r].IsRejected;
                form.Lines[r].RejectReason = form.Lines[r].IsRejected ? "Wet" : string.Empty;
                break;
            case RemoveLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
            case TypeReference(var n):
                form.Reference = n == 0 ? string.Empty : $"DR-{n}";
                break;
        }
    }

    // A view over the stand-ins with a new receipt open: everything they answer is answered at once.
    private static ReceivingState Opened()
    {
        var receipts = new InMemoryReceipts();
        var view = new ReceivingState(receipts, receipts, new CurrentUserState(), new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.List.NewInList();
        return view;
    }

    private abstract record Step;

    private sealed record AddLine(int Item, int Quantity) : Step;

    private sealed record TypeQuantity(int Row, int Quantity) : Step;

    private sealed record SwitchUnit(int Row) : Step;

    private sealed record ToggleRejected(int Row) : Step;

    private sealed record RemoveLine(int Row) : Step;

    private sealed record TypeReference(int N) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>Receiving's use cases with nothing saved: two items, flour bought in sacks, and a supplier.</summary>
    private sealed class InMemoryReceipts : IReceiptQueries, IReceiptEditor
    {
        private static readonly ReceivingChoices All = new(
            [
                new ReceivingItemChoice(1, "F1", "Flour", true, true, 90, 1, "A1", 1, 2, 25m, null, null),
                new ReceivingItemChoice(2, "S1", "Sugar", true, false, null, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg"), new UnitOfMeasureDetail(2, "sack", "sk")],
            [new LocationDetail(1, "Warehouse", true, [])],
            [new Choice(1, "Mills Co", true)]);

        public Task<IReadOnlyList<ReceiptSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ReceiptSummary>>([]);

        public Task<ReceiptDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ReceivingChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);

        public Task<int> SaveAsync(ReceiptSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> PostAsync(ReceiptSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task DeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
