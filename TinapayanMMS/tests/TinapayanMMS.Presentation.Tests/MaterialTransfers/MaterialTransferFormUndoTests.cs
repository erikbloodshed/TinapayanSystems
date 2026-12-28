using System.Globalization;
using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Printing;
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

    [Test]
    public Task Its_total_leaves_out_a_line_without_a_cost_and_says_so() => UiThread.RunAsync(() =>
    {
        using var view = Opened();
        var form = view.Form!;
        TransferLineRow Add(int item, decimal quantity)
        {
            var row = form.NewLine();
            form.Lines.Add(row);
            row.Item = form.Choices.Items.Single(i => i.Id == item);
            row.Quantity = quantity;
            return row;
        }

        var sugar = Add(2, 3m);
        (form.UnitCostOf(sugar), form.AmountOf(sugar), form.TotalText, form.UncostedText).Should().Be(
            ((decimal?)null, (decimal?)null, (string?)null, (string?)"* 1 line without a cost"), "with nothing to add there's no total");
        var flour = Add(1, 2m);
        Add(2, 1m);

        (form.UnitCostOf(flour), form.AmountOf(flour)).Should().Be((1250m, 2500m));
        (form.TotalText, form.UncostedText).Should().Be((2500m.ToString("N2", CultureInfo.CurrentCulture) + " *", "* 2 lines without a cost"));
        var printed = FormPrintouts.Of(form, new DateTime(2026, 12, 9)).Tables.Single();
        printed.Columns.Select(c => c.Header).Should().Equal(["Item", "Quantity", "Unit", "Place", "Date", "Unit Cost", "Amount"], "nothing is transferred yet");
        printed.Total![^1].Should().Be(form.TotalText);
        printed.Note.Should().Be(form.UncostedText);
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

    // It's made before the view has loaded, and may be left open overnight.
    [Test]
    public Task The_new_form_the_view_opens_on_takes_the_users_location_and_each_days_date_until_its_typed_into() => UiThread.RunAsync(async () =>
    {
        var clock = new TestClock(new DateTime(2026, 12, 9));
        using var view = Opened(clock, startsNew: false);
        var form = view.Form!;
        view.IsBlank(view.Tabs.Active!).Should().BeTrue();
        (form.TransferredOnValue, form.Location?.Name, form.HasUnsavedChanges).Should().Be((new DateOnly(2026, 12, 9), "Warehouse", false));

        clock.Advance(TimeSpan.FromDays(1));
        await view.LoadCommand.ExecuteAsync();
        (form.TransferredOnValue, form.HasUnsavedChanges).Should().Be((new DateOnly(2026, 12, 10), false));

        form.SlipNumber = "118";
        clock.Advance(TimeSpan.FromDays(1));
        await view.LoadCommand.ExecuteAsync();
        (view.Form, form.TransferredOnValue, form.SlipNumber, form.HasUnsavedChanges).Should().Be((form, new DateOnly(2026, 12, 10), "118", true));
    });

    [Test]
    public Task The_untouched_new_form_follows_the_default_location_even_one_removed() => UiThread.RunAsync(async () =>
    {
        var transfers = new InMemoryTransfers();
        using var view = Opened(startsNew: false, transfers: transfers);
        var form = view.Form!;
        form.Location?.Name.Should().Be("Warehouse");

        transfers.Locations = [new LocationDetail(1, "Warehouse", true, []), new LocationDetail(2, "Annex", true, []) { IsDefault = true }];
        await view.LoadCommand.ExecuteAsync();
        (form.Location?.Name, form.HasUnsavedChanges).Should().Be(("Annex", false));

        transfers.Locations = [new LocationDetail(1, "Warehouse", true, [])];
        await view.LoadCommand.ExecuteAsync();
        (form.Location?.Name, form.HasUnsavedChanges).Should().Be(("Warehouse", false));
    });

    [Test]
    public Task Redo_doesnt_bring_back_the_day_before_in_a_new_form_put_right_for_today() => UiThread.RunAsync(async () =>
    {
        var clock = new TestClock(new DateTime(2026, 12, 9));
        using var view = Opened(clock, startsNew: false);
        var form = view.Form!;
        IUndoRecorder recorder = form;
        recorder.BeginUndoStep();
        form.SlipNumber = "118";
        recorder.EndUndoStep();
        form.TryUndo().Should().BeTrue();
        form.HasUnsavedChanges.Should().BeFalse();

        await view.LoadCommand.ExecuteAsync();
        form.RedoCommand.CanExecute().Should().BeTrue("the same day changes nothing in it");

        clock.Advance(TimeSpan.FromDays(1));
        await view.LoadCommand.ExecuteAsync();

        form.RedoCommand.CanExecute().Should().BeFalse();
        (form.TransferredOnValue, form.SlipNumber, form.HasUnsavedChanges).Should().Be((new DateOnly(2026, 12, 10), string.Empty, false));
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

    private static MaterialTransfersState Opened(TestClock? clock = null, bool startsNew = true, InMemoryTransfers? transfers = null)
    {
        transfers ??= new InMemoryTransfers();
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "keeper", "Keeper", false, [new AreaRight(AccessArea.MaterialTransfers, true, true)]));
        var view = new MaterialTransfersState(new Transferring(transfers, transfers, transfers), user, new InMemoryViewStateStore(), clock ?? new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        if (startsNew)
        {
            view.List.NewInList();
        }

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
            false,
            [new ItemCost(1, 1250m, 25m)]);

        public IReadOnlyList<LocationDetail> Locations { get; set; } = All.Locations;

        public Task<IReadOnlyList<MaterialTransferSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MaterialTransferSummary>>([]);

        public Task<MaterialTransferDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MaterialTransferChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All with { Locations = Locations });

        public Task<int> SaveAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> TransferAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task ReopenAsync(MaterialTransferStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(MaterialTransferStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<DepartmentDetail>> GetAllAsync(CancellationToken cancellationToken) => Task.FromResult(All.Departments);

        public Task SaveAsync(LookupTableChanges<DepartmentDetail> changes, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
