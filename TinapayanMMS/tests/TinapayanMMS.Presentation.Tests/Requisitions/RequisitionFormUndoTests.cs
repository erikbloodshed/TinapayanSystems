using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Requisitions;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Requisitions;

/// <summary>
/// A requisition's form and its undo history, by CsCheck's random sequences with no database: lines added, quantities
/// typed, units switched, lines taken out, the department picked, Undo and Redo, beside a model of the history.
/// </summary>
public class RequisitionFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Select(Gen.Int[0, 1], Gen.Int[1, 4]).Select((i, q) => (Step)new AddLine(i, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, q) => (Step)new TypeQuantity(r, q)),
        Gen.Int[0, 3].Select(r => (Step)new SwitchUnit(r)),
        Gen.Int[0, 3].Select(r => (Step)new RemoveLine(r)),
        Gen.Int[0, 2].Select(d => (Step)new PickDepartment(d)),
        Gen.Const<Step>(new Undo()),
        Gen.Const<Step>(new Redo()));

    [Test]
    public Task The_form_stands_where_its_history_does_and_is_dirty_exactly_when_it_differs_from_what_was_saved() => UiThread.RunAsync(() =>
    {
        Steps.Array[0, 40].Sample(steps =>
        {
            using var view = Opened();
            var form = view.Form!;
            var model = new UndoModel<RequisitionFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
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

    private static void Apply(RequisitionForm form, Step step)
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
                form.Lines[r].Quantity = quantity == 0 ? null : quantity;
                break;
            case SwitchUnit(var r) when r < form.Lines.Count:
                var line = form.Lines[r];
                line.Unit = form.UnitsFor(line).FirstOrDefault(u => u.Id != line.Unit?.Id) ?? line.Unit;
                break;
            case RemoveLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
            case PickDepartment(var d):
                form.Department = d == 0 ? null : form.Departments.First(x => x.Id == d);
                break;
        }
    }

    private static RequisitionsState Opened()
    {
        var requisitions = new InMemoryRequisitions();
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "requester", "Requester", false, [new AreaRight(AccessArea.Requisitions, true, true, false)]));
        var view = new RequisitionsState(new Requisitioning(requisitions, requisitions, requisitions), new Releasing(requisitions, requisitions, new LoggerConfiguration().CreateLogger()), user, new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.List.NewInList();
        return view;
    }

    private abstract record Step;

    private sealed record AddLine(int Item, int Quantity) : Step;

    private sealed record TypeQuantity(int Row, int Quantity) : Step;

    private sealed record SwitchUnit(int Row) : Step;

    private sealed record RemoveLine(int Row) : Step;

    private sealed record PickDepartment(int Department) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>Requisitions' use cases with nothing saved: flour issued in bags, sugar in kilograms.</summary>
    private sealed class InMemoryRequisitions : IRequisitionQueries, IRequisitionEditor, IReleaseQueries, IReleaseEditor, IDepartmentEditor
    {
        private static readonly RequisitionChoices All = new(
            [
                new ReceivingItemChoice(1, "F1", "Flour", true, true, 90, 1, "A1", 1, null, null, 2, 25m),
                new ReceivingItemChoice(2, "S1", "Sugar", true, false, null, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg"), new UnitOfMeasureDetail(2, "bag", "bag")],
            [new LocationDetail(1, "Warehouse", true, [])],
            [new DepartmentDetail(1, "Production", true), new DepartmentDetail(2, "Kitchen", true)]);

        public Task<IReadOnlyList<RequisitionSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RequisitionSummary>>([]);

        public Task<RequisitionDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RequisitionChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);

        public Task<int> SaveAsync(RequisitionSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> SubmitAsync(RequisitionSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task ApproveAsync(RequisitionApproval approval, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RejectAsync(RequisitionStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CloseShortAsync(RequisitionStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CancelAsync(RequisitionStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ReleasePlan> GetPlanAsync(int requisitionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> PostAsync(ReleaseRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<DepartmentDetail>> GetAllAsync(CancellationToken cancellationToken) => Task.FromResult(All.Departments);

        public Task SaveAsync(LookupTableChanges<DepartmentDetail> changes, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
