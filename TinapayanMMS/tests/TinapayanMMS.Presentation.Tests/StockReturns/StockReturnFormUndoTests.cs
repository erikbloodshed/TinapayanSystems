using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockReturns;

namespace TinapayanMMS.Presentation.Tests.StockReturns;

/// <summary>
/// A return's form and its undo history (docs/adr/0050), by CsCheck's random sequences with no database: the supplier
/// picked, lines added taking back what came on its orders, quantities and reasons typed, lines taken out, Undo and Redo,
/// beside a model of the history.
/// </summary>
public class StockReturnFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Int[0, 2].Select(s => (Step)new PickSupplier(s)),
        Gen.Select(Gen.Int[0, 1], Gen.Int[1, 4]).Select((l, q) => (Step)new AddLine(l, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, q) => (Step)new TypeQuantity(r, q)),
        Gen.Int[0, 3].Select(r => (Step)new TypeReason(r)),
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
            var model = new UndoModel<StockReturnFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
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

    private static void Apply(StockReturnForm form, Step step)
    {
        switch (step)
        {
            case PickSupplier(var s) when form.CanPickParty:
                form.Supplier = s == 0 ? null : form.Suppliers.First(x => x.Id == s);
                break;
            case AddLine(var source, var quantity):
                var row = form.NewLine();
                form.Lines.Add(row);
                row.SourceLineId = InMemoryReturns.Sources[source].SourceLineId;
                row.Quantity = quantity;
                break;
            case TypeQuantity(var r, var quantity) when r < form.Lines.Count:
                form.Lines[r].Quantity = quantity == 0 ? null : quantity;
                break;
            case TypeReason(var r) when r < form.Lines.Count:
                form.Lines[r].Reason += "x";
                break;
            case RemoveLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
        }
    }

    private static StockReturnsState Opened()
    {
        var returns = new InMemoryReturns();
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "keeper", "Keeper", false, [new AreaRight(AccessArea.Returns, true, true)]));
        var view = new StockReturnsState(returns, returns, user, new InMemoryViewStateStore(), new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.List.NewInList();
        return view;
    }

    private abstract record Step;

    private sealed record PickSupplier(int Supplier) : Step;

    private sealed record AddLine(int Source, int Quantity) : Step;

    private sealed record TypeQuantity(int Row, int Quantity) : Step;

    private sealed record TypeReason(int Row) : Step;

    private sealed record RemoveLine(int Row) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>Returns' use cases with nothing saved: flour that came on an order, on two shelves, from either supplier.</summary>
    private sealed class InMemoryReturns : IStockReturnQueries, IStockReturnEditor
    {
        public static readonly ReturnSourceLine[] Sources =
        [
            new(11, 1, "PO-2026-0001", 1, 1, "A1", true, 80m, 0m, new DateOnly(2026, 12, 9)),
            new(12, 1, "PO-2026-0001", 1, 1, "B2", true, 60m, 10m, new DateOnly(2026, 12, 9)),
        ];

        private static readonly StockReturnChoices All = new(
            [new ReceivingItemChoice(1, "Flour", true, 1, "A1", 1, null, null, null, null)],
            [new UnitOfMeasureDetail(1, "kilogram", "kg")],
            [new LocationDetail(1, "Warehouse", true, ["A1", "B2"])],
            [new Choice(1, "Mills Co", true), new Choice(2, "Sugar Co", true)],
            [new DepartmentDetail(1, "Production", true)],
            ReceivingFields.Default);

        public Task<IReadOnlyList<StockReturnSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StockReturnSummary>>([]);

        public Task<StockReturnDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<StockReturnChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);

        public Task<IReadOnlyList<ReturnSourceLine>> SourcesAsync(ReturnDirection direction, int partyId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReturnSourceLine>>(Sources);

        public Task<int> SaveAsync(StockReturnSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> ReturnAsync(StockReturnSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task ReopenAsync(StockReturnStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(StockReturnStep step, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
