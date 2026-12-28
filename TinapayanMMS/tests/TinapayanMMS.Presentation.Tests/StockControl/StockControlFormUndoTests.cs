using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;

namespace TinapayanMMS.Presentation.Tests.StockControl;

/// <summary>
/// Stock Control's forms and their undo histories, by CsCheck's random sequences with no database: an adjustment's lines
/// (a place picked or a new one typed, the new quantity or the difference), a transfer's (Add by Location, where each goes),
/// and a count sheet's (Add by Item, Add by Location, lines taken out), with Undo and Redo, beside a model of the history.
/// </summary>
public class StockControlFormUndoTests
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    private static readonly Gen<AdjustmentStep> AdjustmentSteps = Gen.OneOf<AdjustmentStep>(
        Gen.Select(Gen.Int[0, 2], Gen.Int[0, 60]).Select((l, q) => (AdjustmentStep)new PickPlace(l, q)),
        Gen.Select(Gen.Int[0, 1], Gen.Int[1, 9]).Select((i, q) => (AdjustmentStep)new NewPlace(i, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[-5, 5]).Select((r, d) => (AdjustmentStep)new TypeDifference(r, d)),
        Gen.Int[0, 3].Select(r => (AdjustmentStep)new RemoveAdjustmentLine(r)),
        Gen.Const<AdjustmentStep>(new UndoAdjustment()),
        Gen.Const<AdjustmentStep>(new RedoAdjustment()));

    private static readonly Gen<TransferStep> TransferSteps = Gen.OneOf<TransferStep>(
        Gen.Int[0, 1].Select(l => (TransferStep)new AddByLocation(l)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 1]).Select((r, l) => (TransferStep)new SendTo(r, l)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 30]).Select((r, q) => (TransferStep)new TypeTransferQuantity(r, q)),
        Gen.Int[0, 3].Select(r => (TransferStep)new RemoveTransferLine(r)),
        Gen.Const<TransferStep>(new UndoTransfer()),
        Gen.Const<TransferStep>(new RedoTransfer()));

    private static readonly Gen<CountStep> CountSteps = Gen.OneOf<CountStep>(
        Gen.Int[0, 1].Select(i => (CountStep)new AddItem(i)),
        Gen.Int[0, 1].Select(l => (CountStep)new AddLocation(l)),
        Gen.Int[0, 3].Select(r => (CountStep)new RemoveCountLine(r)),
        Gen.Const<CountStep>(new UndoCount()),
        Gen.Const<CountStep>(new RedoCount()));

    [Test]
    public Task An_adjustment_stands_where_its_history_does() => UiThread.RunAsync(() =>
    {
        AdjustmentSteps.Array[0, 40].Sample(steps =>
        {
            using var view = new AdjustmentsState(new StockAdjustmentServices(Stand.In, Stand.In, Stand.In), Keeper(), new InMemoryViewStateStore(), Clock(), Logger);
            Open(view, () => view.List.NewInList());
            var form = view.Form!;
            var model = new UndoModel<StockAdjustmentFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
            foreach (var step in steps)
            {
                var before = form.Snapshot();
                if (step is UndoAdjustment)
                {
                    model.Undone(form.TryUndo());
                }
                else if (step is RedoAdjustment)
                {
                    model.Redone(form.TryRedo());
                }
                else
                {
                    Edit(form, () => Apply(form, step));
                    model.Edited(before, form.Snapshot());
                }

                model.ShouldMatch(form.History, form.Snapshot(), $"after {step}");
                form.Lines.Should().OnlyContain(l => l.After == null || l.After == l.OnHand + l.Change, "the new quantity is what's on hand and the difference");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    [Test]
    public Task A_transfer_stands_where_its_history_does() => UiThread.RunAsync(() =>
    {
        TransferSteps.Array[0, 40].Sample(steps =>
        {
            using var view = new StockTransfersState(Stand.In, Stand.In, Stand.In, new InMemoryViewStateStore(), Clock(), Logger);
            Open(view, () => view.List.NewInList());
            var form = view.Form!;
            var model = new UndoModel<StockTransferFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
            foreach (var step in steps)
            {
                var before = form.Snapshot();
                if (step is UndoTransfer)
                {
                    model.Undone(form.TryUndo());
                }
                else if (step is RedoTransfer)
                {
                    model.Redone(form.TryRedo());
                }
                else
                {
                    Edit(form, () => Apply(form, step));
                    model.Edited(before, form.Snapshot());
                }

                model.ShouldMatch(form.History, form.Snapshot(), $"after {step}");
                form.Lines.Select(l => l.Place).Where(p => p is not null).Should().OnlyHaveUniqueItems("Add by Location skips a place already on a line");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    // Where the shop allows negative stock, a list of places also gives one at 0 (docs/adr/0022), so a release can take
    // from the place whose receipt isn't typed in yet. Add by Location brings stock in by the barrowload, and a place that's
    // been emptied keeps its row for good, so it must leave those out or a year's dead places land on one form.
    [Test]
    public Task Add_by_location_leaves_out_a_place_with_nothing_at_it_where_negative_stock_is_allowed() => UiThread.RunAsync(() =>
    {
        var emptied = Stand.Choices.Places[0] with { Quantity = 0m };
        var stand = new Stand
        {
            Offering = Stand.Choices with { AllowsNegativeStock = true, Places = [emptied, .. Stand.Choices.Places.Skip(1)] },
        };
        using var view = new StockTransfersState(stand, stand, stand, new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.List.NewInList());
        var form = view.Form!;

        Edit(form, () =>
        {
            form.From = form.Choices.Locations.First(l => l.Id == emptied.LocationId);
            form.AddByLocationCommand.ExecuteAsync();
        });

        form.Choices.Places.Should().Contain(emptied, "the emptied place is still there to pick by hand");
        form.Lines.Select(l => l.Place).Should().NotContain(emptied).And.OnlyContain(p => p!.Quantity != 0m);
        return Task.CompletedTask;
    });

    // The table's first empty row is made as it's drawn, before To is picked.
    [Test]
    public Task A_transfers_new_line_goes_where_To_says_once_its_typed_into() => UiThread.RunAsync(() =>
    {
        using var view = new StockTransfersState(Stand.In, Stand.In, Stand.In, new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.List.NewInList());
        var form = view.Form!;
        var (first, itsOwn) = (form.NewLine(), form.NewLine());
        form.To = Stand.Choices.Locations[1];
        form.ToSublocation = "C1";
        (first.To, first.ToSublocation).Should().Be((null, string.Empty));

        first.Item = Stand.Choices.Items[0];
        itsOwn.To = Stand.Choices.Locations[0];
        itsOwn.Item = Stand.Choices.Items[1];

        (first.To, first.ToSublocation).Should().Be((Stand.Choices.Locations[1], "C1"));
        (itsOwn.To, itsOwn.ToSublocation).Should().Be((Stand.Choices.Locations[0], string.Empty), "it was given a place of its own first");
        return Task.CompletedTask;
    });

    [Test]
    public Task A_transfers_line_with_its_shelf_typed_first_still_goes_where_To_says() => UiThread.RunAsync(() =>
    {
        using var view = new StockTransfersState(Stand.In, Stand.In, Stand.In, new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.List.NewInList());
        var form = view.Form!;
        form.To = Stand.Choices.Locations[0];
        form.ToSublocation = "A1";
        var line = form.NewLine();

        line.ToSublocation = "B2";

        (line.To, line.ToSublocation).Should().Be((Stand.Choices.Locations[0], "B2"));
        return Task.CompletedTask;
    });

    // Undo draws every line anew, a blank one between two others with them.
    [Test]
    public Task A_blank_line_put_back_by_Undo_still_goes_where_To_says() => UiThread.RunAsync(() =>
    {
        using var view = new StockTransfersState(Stand.In, Stand.In, Stand.In, new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.List.NewInList());
        var form = view.Form!;
        Edit(form, () => Apply(form, new AddByLocation(0)));
        form.To = Stand.Choices.Locations[1];
        Edit(form, () => form.Lines.Insert(1, form.NewLine()));
        Edit(form, () => form.Lines[0].Quantity = 1m);
        form.TryUndo().Should().BeTrue();
        var blank = form.Lines[1];
        blank.IsBlank.Should().BeTrue();

        blank.Item = Stand.Choices.Items[0];

        blank.To.Should().Be(Stand.Choices.Locations[1]);
        return Task.CompletedTask;
    });

    // Left out, the lines under it would be numbered one short of the table's rows.
    [Test]
    public Task A_row_left_blank_between_two_others_is_saved_to_be_refused_by_its_number() => UiThread.RunAsync(() =>
    {
        using var view = new AdjustmentsState(new StockAdjustmentServices(Stand.In, Stand.In, Stand.In), Keeper(), new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.List.NewInList());
        var form = view.Form!;
        Edit(form, () => Apply(form, new PickPlace(0, 5)));
        Edit(form, () => Apply(form, new PickPlace(1, 6)));

        Edit(form, () => form.Lines.Insert(1, form.NewLine()));
        form.Snapshot().Lines.Select(l => l.ItemId).Should().Equal(1, null, 1);

        form.TryUndo().Should().BeTrue();
        form.Lines.Should().OnlyContain(l => !l.IsBlank).And.HaveCount(2);
        form.Lines.Add(form.NewLine());
        form.Snapshot().Lines.Should().HaveCount(2, "one left blank at the bottom is no line");
        return Task.CompletedTask;
    });

    // A wastage report has no Location column: a line whose place has nothing left now (all of it wasted, here) still
    // names its place, at 0, on the screen and on the printout.
    [Test]
    public Task A_wastage_line_keeps_its_place_once_nothing_is_left_there() => UiThread.RunAsync(() =>
    {
        var stand = new Stand
        {
            Saved = new StockAdjustmentDetail(7, AdjustmentKind.Wastage, "WR-2026-0001", AdjustmentStatus.Posted, new DateOnly(2026, 12, 9), null, null, 1, null, null, null, null,
                [new StockAdjustmentLineDetail(1, 2, "C9", 4m, -4m, WastageReason.Spoiled)]),
        };
        using var view = new WastageState(new StockAdjustmentServices(stand, stand, stand), Keeper(), new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.OpenRecord(7));
        var form = view.Form!;

        form.Lines.Where(l => !l.IsBlank).Should().ContainSingle().Which.Place.Should().Be(new StockAtPlace(1, 2, "Chiller", "C9", 0m));
        FormPrintouts.Of(form, new DateTime(2026, 12, 9)).Tables.Single().Rows.Single()[1].Should().Be("Chiller/C9");
        return Task.CompletedTask;
    });

    [Test]
    public Task A_count_sheet_stands_where_its_history_does_with_one_line_per_place() => UiThread.RunAsync(() =>
    {
        CountSteps.Array[0, 40].Sample(steps =>
        {
            using var view = new CountSheetsState(new CountSheetServices(Stand.In, Stand.In, Stand.In), Keeper(), new InMemoryViewStateStore(), Clock(), Logger);
            Open(view, () => view.List.NewInList());
            var form = view.Form!;
            var model = new UndoModel<CountSheetFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
            foreach (var step in steps)
            {
                var before = form.Snapshot();
                if (step is UndoCount)
                {
                    model.Undone(form.TryUndo());
                }
                else if (step is RedoCount)
                {
                    model.Redone(form.TryRedo());
                }
                else
                {
                    Edit(form, () => Apply(form, step));
                    model.Edited(before, form.Snapshot());
                }

                model.ShouldMatch(form.History, form.Snapshot(), $"after {step}");
                form.Lines.Select(l => CountSheetForm.PlaceOf(l.Place)).Should().OnlyHaveUniqueItems("a place is counted on one line");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    // Flour by the 25 kg sack, sugar by the kilogram, on a sheet at that step.
    private static Stand CountedBySack(CountSheetStatus status, params CountSheetLineDetail[] lines) => new()
    {
        Offering = Stand.Choices with
        {
            Items = [Stand.Choices.Items[0] with { PurchasingUnitId = 2, PurchasingFactor = 25m, CountingUnitId = 2, CountingFactor = 25m }, Stand.Choices.Items[1]],
            Units = [.. Stand.Choices.Units, new UnitOfMeasureDetail(2, "sack", "sk")],
        },
        SavedCount = new CountSheetDetail(1, "CS-2026-0001", status, new DateOnly(2026, 12, 9), null, null, null, null, null, null, lines),
    };

    private static CountSheetsState Counting(Stand stand)
    {
        var view = new CountSheetsState(new CountSheetServices(stand, stand, stand), Keeper(), new InMemoryViewStateStore(), Clock(), Logger);
        Open(view, () => view.OpenRecord(1));
        return view;
    }

    private static string[] Headings(PrintedTable table) => [.. table.Columns.Select(c => c.Header)];

    [Test]
    public Task A_count_by_the_sack_adds_up_its_sacks_and_what_s_loose_and_sends_both() => UiThread.RunAsync(async () =>
    {
        // Started at 25 kg to the sack; the item's is 50 now, which is for the next count.
        var stand = CountedBySack(CountSheetStatus.InProgress, new(1, 1, "A1", 90m, null, 2, 25m), new(2, 1, string.Empty, 10m, null));
        stand = new Stand { Offering = stand.Offering with { Items = [stand.Offering.Items[0] with { CountingFactor = 50m }, stand.Offering.Items[1]] }, SavedCount = stand.SavedCount };
        using var view = Counting(stand);
        var form = view.Form!;
        var (flour, sugar) = (form.Lines[0], form.Lines[1]);

        flour.Loose = 7.5m;
        (flour.Counted, flour.Difference).Should().Be((7.5m, -82.5m), "what's loose counts with no sacks typed");
        flour.Typed = 3m;
        sugar.Typed = 12m;

        (flour.Counted, flour.Difference, sugar.Counted, sugar.Difference).Should().Be((82.5m, -7.5m, 12m, 2m));
        (form.HasLoose(flour), form.HasLoose(sugar), form.CountingUnitOf(flour), form.CountingUnitOf(sugar)).Should().Be((true, false, "sk", "kg"));
        form.CountingUnitTextOf(flour).Should().Be("sk (= 25 kg)");
        await form.SaveCommand.ExecuteAsync();
        stand.SentCount!.Sheet.Lines.Should().Equal(
            new CountSheetLineDetail(1, 1, "A1", null, 82.5m, 2, 25m, 3m, 7.5m), new CountSheetLineDetail(2, 1, string.Empty, null, 12m));
    });

    [Test]
    public Task A_count_sheet_prints_its_sacks_and_what_s_loose_each_with_its_unit() => UiThread.RunAsync(() =>
    {
        var at = new DateTime(2026, 12, 9);
        using var counting = Counting(CountedBySack(CountSheetStatus.InProgress, new(1, 1, "A1", 90m, 82.5m, 2, 25m, 3m, 7.5m), new(2, 1, string.Empty, 10m, 12m)));
        using var open = Counting(CountedBySack(CountSheetStatus.Open, new CountSheetLineDetail(1, 1, "A1", null, null)));
        using var plain = Counting(CountedBySack(CountSheetStatus.Open, new CountSheetLineDetail(2, 1, string.Empty, null, null)));

        var full = FormPrintouts.Of(counting.Form!, blind: false, at).Tables.Single();
        var blind = FormPrintouts.Of(counting.Form!, blind: true, at).Tables.Single();
        var unstarted = FormPrintouts.Of(open.Form!, blind: true, at).Tables.Single();
        var byKilo = FormPrintouts.Of(plain.Form!, blind: true, at).Tables.Single();

        Headings(full).Should().Equal("Item", "Place", "Expected", "Counted", "Unit", "Loose", "Total", "Difference", "Unit");
        full.Rows[0].Should().Equal("Flour", "Warehouse/A1", "90", "3", "sk", "7.5", "82.5", "-7.5", "kg");
        full.Rows[1].Should().Equal("Sugar", "Warehouse", "10", "12", "kg", "—", "12", "2", "kg");
        Headings(blind).Should().Equal("Item", "Place", "Counted", "Unit", "Loose", "Unit");
        blind.Rows[0].Should().Equal("Flour", "Warehouse/A1", "", "sk", "", "kg");
        unstarted.Rows.Single().Should().Equal(["Flour", "Warehouse/A1", "", "sk", "", "kg"], "one not started yet has its item's unit as it is");
        Headings(byKilo).Should().Equal("Item", "Place", "Counted", "Unit");
        return Task.CompletedTask;
    });

    private static void Edit(IUndoRecorder recorder, Action edit)
    {
        recorder.BeginUndoStep();
        edit();
        recorder.EndUndoStep();
    }

    private static void Open(RecordViewState<StockAdjustmentForm> view, Action startNew)
    {
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        startNew();
    }

    private static void Open(RecordViewState<StockTransferForm> view, Action startNew)
    {
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        startNew();
    }

    private static void Open(RecordViewState<CountSheetForm> view, Action startNew)
    {
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        startNew();
    }

    private static void Apply(StockAdjustmentForm form, AdjustmentStep step)
    {
        switch (step)
        {
            case PickPlace(var l, var after):
                var row = form.NewLine();
                row.Item = Stand.Choices.Items[0];
                row.Place = form.PlacesFor(row).ToList()[l % form.PlacesFor(row).Count()];
                row.After = after;
                form.Lines.Add(row);
                break;
            case NewPlace(var i, var quantity):
                var found = form.NewLine();
                found.Item = Stand.Choices.Items[i];
                found.Location = Stand.Choices.Locations[1];
                found.Sublocation = "C9";
                found.Change = quantity;
                form.Lines.Add(found);
                break;
            case TypeDifference(var r, var difference) when r < form.Lines.Count:
                form.Lines[r].Change = difference == 0 ? null : difference;
                break;
            case RemoveAdjustmentLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
        }
    }

    private static void Apply(StockTransferForm form, TransferStep step)
    {
        switch (step)
        {
            case AddByLocation(var l):
                form.From = Stand.Choices.Locations[l];
                form.To = Stand.Choices.Locations[1 - l];
                form.AddByLocationCommand.ExecuteAsync();
                break;
            case SendTo(var r, var l) when r < form.Lines.Count:
                form.Lines[r].To = Stand.Choices.Locations[l];
                break;
            case TypeTransferQuantity(var r, var quantity) when r < form.Lines.Count:
                form.Lines[r].Quantity = quantity == 0 ? null : quantity;
                break;
            case RemoveTransferLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
        }
    }

    private static void Apply(CountSheetForm form, CountStep step)
    {
        switch (step)
        {
            case AddItem(var i):
                form.AddItem = Stand.Choices.Items[i];
                form.AddByItemCommand.ExecuteAsync();
                break;
            case AddLocation(var l):
                form.AddLocation = Stand.Choices.Locations[l];
                form.AddByLocationCommand.ExecuteAsync();
                break;
            case RemoveCountLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
        }
    }

    private static CurrentUserState Keeper()
    {
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "keeper", "Keeper", false, [new AreaRight(AccessArea.StockControl, true, true)]));
        return user;
    }

    private static TestClock Clock() => new(new DateTime(2026, 12, 9));

    private abstract record AdjustmentStep;

    private sealed record PickPlace(int Place, int After) : AdjustmentStep;

    private sealed record NewPlace(int Item, int Quantity) : AdjustmentStep;

    private sealed record TypeDifference(int Row, int Difference) : AdjustmentStep;

    private sealed record RemoveAdjustmentLine(int Row) : AdjustmentStep;

    private sealed record UndoAdjustment : AdjustmentStep;

    private sealed record RedoAdjustment : AdjustmentStep;

    private abstract record TransferStep;

    private sealed record AddByLocation(int From) : TransferStep;

    private sealed record SendTo(int Row, int Location) : TransferStep;

    private sealed record TypeTransferQuantity(int Row, int Quantity) : TransferStep;

    private sealed record RemoveTransferLine(int Row) : TransferStep;

    private sealed record UndoTransfer : TransferStep;

    private sealed record RedoTransfer : TransferStep;

    private abstract record CountStep;

    private sealed record AddItem(int Item) : CountStep;

    private sealed record AddLocation(int Location) : CountStep;

    private sealed record RemoveCountLine(int Row) : CountStep;

    private sealed record UndoCount : CountStep;

    private sealed record RedoCount : CountStep;

    /// <summary>Stock Control's use cases with nothing saved: flour at three places across two locations, sugar at one.</summary>
    private sealed class Stand :
        IStockControlQueries, IStockAdjustmentQueries, IStockAdjustmentEditor, IStockTransferQueries, IStockTransferEditor, ICountSheetQueries, ICountSheetEditor
    {
        public static readonly StockControlChoices Choices = new(
            [
                new ReceivingItemChoice(1, "Flour", true, 1, "A1", 1, null, null, null, null),
                new ReceivingItemChoice(2, "Sugar", true, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg")],
            [new LocationDetail(1, "Warehouse", true, ["A1", "B2"]), new LocationDetail(2, "Chiller", true, ["C1"])],
            [
                new StockAtPlace(1, 1, "Warehouse", "A1", 30m),
                new StockAtPlace(1, 1, "Warehouse", "B2", 20m),
                new StockAtPlace(1, 2, "Chiller", "C1", 15m),
                new StockAtPlace(2, 1, "Warehouse", string.Empty, 10m),
            ],
            AllowsNegativeStock: false);

        // Declared after Choices: a static field initializer runs in declaration order, so In would offer null before it.
        public static readonly Stand In = new();

        /// <summary>What this stand offers: the shared set unless a test gives it another.</summary>
        public StockControlChoices Offering { get; init; } = Choices;

        public Task<StockControlChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(Offering);

        public Task<IReadOnlyList<StockAdjustmentSummary>> ListAsync(AdjustmentKind kind, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StockAdjustmentSummary>>(Saved is { } saved && saved.Kind == kind
                ? [new StockAdjustmentSummary(saved.Id, saved.Kind, saved.Number, saved.Status, saved.AdjustedOn, 1, "Keeper", saved.UpdatedAt)]
                : []);

        /// <summary>The one adjustment or wastage report it has saved, when a test gives it one.</summary>
        public StockAdjustmentDetail? Saved { get; init; }

        Task<StockAdjustmentDetail> IStockAdjustmentQueries.GetAsync(int id, CancellationToken cancellationToken) =>
            Saved is { } saved ? Task.FromResult(saved) : throw new NotSupportedException();

        public Task<int> SaveAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> PostAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task DeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IReadOnlyList<StockTransferSummary>> IStockTransferQueries.ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StockTransferSummary>>([]);

        Task<StockTransferDetail> IStockTransferQueries.GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> SaveAsync(StockTransferSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> PostAsync(StockTransferSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        Task<IReadOnlyList<CountSheetSummary>> ICountSheetQueries.ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CountSheetSummary>>(SavedCount is { } s ? [new CountSheetSummary(s.Id, s.Number!, s.Status, s.CountedOn, s.Remarks, s.UpdatedAt)] : []);

        /// <summary>The one count sheet it has saved, when a test gives it one.</summary>
        public CountSheetDetail? SavedCount { get; init; }

        /// <summary>What was last sent to save.</summary>
        public CountSheetSaveRequest? SentCount { get; private set; }

        Task<CountSheetDetail> ICountSheetQueries.GetAsync(int id, CancellationToken cancellationToken) =>
            SavedCount is { } saved ? Task.FromResult(saved) : throw new NotSupportedException();

        public Task<int> SaveAsync(CountSheetSaveRequest request, CancellationToken cancellationToken)
        {
            SentCount = request;
            return Task.FromResult(1);
        }

        public Task<int> StartAsync(CountSheetSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task<int> CompleteAsync(CountSheetSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task CancelAsync(CountSheetStep step, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
