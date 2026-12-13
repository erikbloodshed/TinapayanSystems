using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Presentation.Returns;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Returns;

/// <summary>
/// A return to stores' form and its undo history, by CsCheck's random sequences with no database: the department switched
/// (taking another's lines away), lines picked from its releases, quantities typed, lines taken out, Undo and Redo, beside
/// a model of the history.
/// </summary>
public class StoresReturnFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Int[0, 1].Select(d => (Step)new PickDepartment(d)),
        Gen.Select(Gen.Int[0, 2], Gen.Int[1, 4]).Select((l, q) => (Step)new AddLine(l, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, q) => (Step)new TypeQuantity(r, q)),
        Gen.Int[0, 3].Select(r => (Step)new RemoveLine(r)),
        Gen.Const<Step>(new Undo()),
        Gen.Const<Step>(new Redo()));

    [Test]
    public Task The_form_stands_where_its_history_does_and_is_dirty_exactly_when_it_differs_from_what_was_saved() => UiThread.RunAsync(() =>
    {
        Steps.Array[0, 40].Sample(steps =>
        {
            using var view = Opened();
            var form = view.Form!;
            var model = new UndoModel<StoresReturnFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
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
                form.Lines.Should().OnlyContain(l => l.Released == null || l.Released.DepartmentId == form.Department!.Id, "a line comes back from its own department");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    private static void Apply(StoresReturnForm form, Step step)
    {
        switch (step)
        {
            case PickDepartment(var d):
                form.Department = form.Departments.Single(x => x.Id == d + 1);
                break;
            case AddLine(var l, var quantity):
                var row = form.NewLine();
                var choices = form.ReleasedFor(row).ToList();
                if (choices.Count > 0)
                {
                    row.Released = choices[l % choices.Count];
                    row.Quantity = quantity;
                    form.Lines.Add(row);
                }

                break;
            case TypeQuantity(var r, var quantity) when r < form.Lines.Count:
                form.Lines[r].Quantity = quantity == 0 ? null : quantity;
                break;
            case RemoveLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
        }
    }

    private static StoresReturnsState Opened()
    {
        var returns = new InMemoryReturns();
        var view = new StoresReturnsState(returns, returns, new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.List.NewInList();
        return view;
    }

    private abstract record Step;

    private sealed record PickDepartment(int Department) : Step;

    private sealed record AddLine(int Line, int Quantity) : Step;

    private sealed record TypeQuantity(int Row, int Quantity) : Step;

    private sealed record RemoveLine(int Row) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>Returns' use cases with nothing saved: flour and sugar released to two departments.</summary>
    private sealed class InMemoryReturns : IStoresReturnQueries, IStoresReturnEditor
    {
        private static readonly StoresReturnChoices All = new(
            [
                new ReceivingItemChoice(1, "F1", "Flour", true, true, 90, 1, "A1", 1, null, null, null, null),
                new ReceivingItemChoice(2, "S1", "Sugar", true, false, null, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg")],
            [
                new ReturnableLine(1, "MIS-2026-0001", new DateOnly(2026, 12, 9), 1, "Production", 1, 1, "L1", null, 1, "Warehouse", "A1", 30m, 0m),
                new ReturnableLine(2, "MIS-2026-0001", new DateOnly(2026, 12, 9), 1, "Production", 2, 2, "S1", null, 1, "Warehouse", string.Empty, 10m, 2m),
                new ReturnableLine(3, "MIS-2026-0002", new DateOnly(2026, 12, 9), 2, "Kitchen", 1, 1, "L1", null, 1, "Warehouse", "A1", 20m, 0m),
            ]);

        public Task<IReadOnlyList<StoresReturnSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StoresReturnSummary>>([]);

        public Task<StoresReturnDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<StoresReturnChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);

        public Task<int> SaveAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> PostAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task DeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
