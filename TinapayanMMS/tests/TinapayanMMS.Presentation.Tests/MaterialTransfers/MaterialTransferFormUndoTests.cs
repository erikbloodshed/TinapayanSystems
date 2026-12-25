using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.MaterialTransfers;

/// <summary>
/// A material transfer's form and its undo history (docs/adr/0050), by CsCheck's random sequences with no database: lines
/// added, quantities typed, units switched, places picked, lines taken out, the department picked, Undo and Redo, beside a
/// model of the history.
/// </summary>
public class MaterialTransferFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Select(Gen.Int[0, 1], Gen.Int[1, 4]).Select((i, q) => (Step)new AddLine(i, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, q) => (Step)new TypeQuantity(r, q)),
        Gen.Int[0, 3].Select(r => (Step)new SwitchUnit(r)),
        Gen.Int[0, 3].Select(r => (Step)new SwitchPlace(r)),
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
            var model = new UndoModel<MaterialTransferFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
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

    // Undo draws every line anew, a blank one between two others with them.
    [Test]
    public Task A_blank_line_put_back_by_Undo_still_takes_the_day_of_the_line_above_it() => UiThread.RunAsync(() =>
    {
        using var view = Opened();
        var form = view.Form!;
        IUndoRecorder recorder = form;
        void Edit(Action edit)
        {
            recorder.BeginUndoStep();
            edit();
            recorder.EndUndoStep();
        }

        Edit(() => Apply(form, new AddLine(0, 1)));
        Edit(() => Apply(form, new AddLine(0, 2)));
        var day = new DateOnly(2026, 12, 3);
        Edit(() => form.Lines[0].IssuedOn = day);
        Edit(() => form.Lines.Insert(1, form.NewLine()));
        Edit(() => form.Lines[2].Quantity = 7m);
        form.TryUndo().Should().BeTrue();
        form.Lines[1].IsBlank.Should().BeTrue();

        form.Lines[1].Item = form.Choices.Items[0];

        form.Lines[1].IssuedOn.Should().Be(day);
        return Task.CompletedTask;
    });

    private static void Apply(MaterialTransferForm form, Step step)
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
            case SwitchPlace(var r) when r < form.Lines.Count:
                var moved = form.Lines[r];
                moved.Place = form.PlacesFor(moved).FirstOrDefault(p => p.Sublocation != moved.Place?.Sublocation) ?? moved.Place;
                break;
            case RemoveLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
            case PickDepartment(var d):
                form.Department = d == 0 ? null : form.Departments.First(x => x.Id == d);
                break;
        }
    }

    private static MaterialTransfersState Opened()
    {
        var transfers = new InMemoryTransfers();
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "keeper", "Keeper", false, [new AreaRight(AccessArea.MaterialTransfers, true, true)]));
        var view = new MaterialTransfersState(new Transferring(transfers, transfers, transfers), user, new InMemoryViewStateStore(), new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.List.NewInList();
        return view;
    }

    private abstract record Step;

    private sealed record AddLine(int Item, int Quantity) : Step;

    private sealed record TypeQuantity(int Row, int Quantity) : Step;

    private sealed record SwitchUnit(int Row) : Step;

    private sealed record SwitchPlace(int Row) : Step;

    private sealed record RemoveLine(int Row) : Step;

    private sealed record PickDepartment(int Department) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>Material Transfers' use cases with nothing saved: flour issued in bags, on two shelves; sugar in kilograms, on one.</summary>
    private sealed class InMemoryTransfers : IMaterialTransferQueries, IMaterialTransferEditor, IDepartmentEditor
    {
        private static readonly MaterialTransferChoices All = new(
            [
                new ReceivingItemChoice(1, "Flour", true, 1, "A1", 1, null, null, 2, 25m),
                new ReceivingItemChoice(2, "Sugar", true, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg"), new UnitOfMeasureDetail(2, "bag", "bag")],
            [new LocationDetail(1, "Warehouse", true, ["A1", "B2"])],
            [new DepartmentDetail(1, "Production", true), new DepartmentDetail(2, "Kitchen", true)],
            [new PlaceStock(1, 1, "Warehouse", "A1", 80m), new PlaceStock(1, 1, "Warehouse", "B2", 60m), new PlaceStock(2, 1, "Warehouse", string.Empty, 10m)],
            ReceivingFields.Default,
            false);

        public Task<IReadOnlyList<MaterialTransferSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MaterialTransferSummary>>([]);

        public Task<MaterialTransferDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MaterialTransferChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);

        public Task<int> SaveAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> TransferAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task ReopenAsync(MaterialTransferStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(MaterialTransferStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<DepartmentDetail>> GetAllAsync(CancellationToken cancellationToken) => Task.FromResult(All.Departments);

        public Task SaveAsync(LookupTableChanges<DepartmentDetail> changes, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
