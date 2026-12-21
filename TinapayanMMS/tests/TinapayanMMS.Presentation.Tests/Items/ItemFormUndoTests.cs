using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.Presentation.Tests.Items;

/// <summary>
/// An item's form and its undo history, by CsCheck's random sequences with no database: each step only what the form lets
/// the user do (a field typed, a unit picked, its conversion answered or cancelled, a supplier's row added or taken out, Undo,
/// Redo), kept beside a model of what
/// the history should hold (UndoModel).
/// </summary>
public class ItemFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Int[0, 3].Select(n => (Step)new TypeName(n)),
        Gen.Int[0, 4].Select(n => (Step)new TypeReorderPoint(n)),
        Gen.Const<Step>(new ToggleInventoryType()),
        Gen.Int[0, 3].Select(n => (Step)new TypeNetWeight(n)),
        Gen.Int[0, 1].Select(n => (Step)new PickLengthUnit(n)),
        Gen.Int[0, 2].Select(n => (Step)new PickPurchasingUnit(n)),
        Gen.Int[0, 2].Select(n => (Step)new PickStandardUnit(n)),
        Gen.Select(Gen.Int[0, 2], Gen.Int[0, 2]).Select((u, a) => (Step)new ConvertStandardUnit(u, a)),
        Gen.Select(Gen.Int[0, 1], Gen.Int[0, 3]).Select((s, p) => (Step)new AddSupplier(s, p)),
        Gen.Int[0, 2].Select(n => (Step)new RemoveSupplier(n)),
        Gen.Const<Step>(new Undo()),
        Gen.Const<Step>(new Redo()));

    [Test]
    public Task The_form_stands_where_its_history_does_and_is_dirty_exactly_when_it_differs_from_what_was_saved() => UiThread.RunAsync(() =>
    {
        Steps.Array[0, 40].Sample(steps =>
        {
            using var view = Opened();
            var form = view.Form!;
            var model = new UndoModel<ItemFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
            model.ShouldMatch(form.History, form.Snapshot(), "as loaded");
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
                        AsStep(form, () => Apply(form, step));
                        model.Edited(before, form.Snapshot());
                        break;
                }

                model.ShouldMatch(form.History, form.Snapshot(), $"after {step}");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    private static void Apply(ItemForm form, Step step)
    {
        switch (step)
        {
            case TypeNetWeight(var n):
                form.Measurements = form.Measurements with { NetWeight = n == 0 ? null : n * 100m };
                break;
            case PickLengthUnit(var n):
                form.Measurements = form.Measurements with { LengthUnit = (LengthUnit)n };
                break;
            case TypeName(var n):
                form.Name = Names[n];
                break;
            case TypeReorderPoint(var n):
                form.ReorderPoint = n == 0 ? null : n * 10m;
                break;
            case ToggleInventoryType:
                form.InventoryType = form.InventoryType == InventoryType.Stocked ? InventoryType.NonStocked : InventoryType.Stocked;
                break;
            case PickPurchasingUnit(var n):
                form.PurchasingUnit = n == 0 ? null : form.Choices.Units[n];
                form.PurchasingFactor = n == 0 ? null : 25m;
                break;
            case PickStandardUnit(var n):
                var before = form.StandardUnit;
                form.StandardUnit = form.Choices.Units[n];
                (form.StandardUnit == before || form.Measurements == ItemMeasurements.None).Should().BeTrue("another unit measures otherwise");
                break;
            case ConvertStandardUnit(var n, var a):
                using (form.AskStandardUnitConversion.RegisterHandler(q => q.SetOutput(Answers[a])))
                {
                    form.PickStandardUnitAsync(form.Choices.Units[n]).IsCompleted.Should().BeTrue("the question is answered at once");
                }

                break;
            case AddSupplier(var s, var p):
                var row = form.NewSupplierRow();
                (row.Supplier, row.LastPrice) = (form.Choices.Suppliers[s], p == 0 ? null : p * 100m);
                form.Suppliers.Add(row);
                break;
            case RemoveSupplier(var n) when n < form.Suppliers.Count:
                form.Suppliers.RemoveAt(n);
                break;
        }
    }

    private static readonly string[] Names = ["Flour", "Bread Flour", "flour", "Cake Flour"];

    // Cancel, a kilogram in grams, and a kilogram in sacks of 25.
    private static readonly decimal?[] Answers = [null, 1000m, 0.04m];

    private static void AsStep(ItemForm form, Action change)
    {
        IUndoRecorder recorder = form;
        recorder.BeginUndoStep();
        change();
        recorder.EndUndoStep();
    }

    // A view over the stand-ins, with Flour open and loaded: everything they answer is answered at once.
    private static ItemsState Opened()
    {
        var items = new InMemoryItems();
        var view = new ItemsState(items, items, new ItemLookupEditors(items, items), items, new InMemoryViewStateStore(), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.OpenRecord(1);
        view.Form!.AreDetailsReady.Should().BeTrue("the stand-ins answer at once");
        return view;
    }

    private abstract record Step;

    private sealed record TypeName(int Name) : Step;

    private sealed record TypeNetWeight(int Hundreds) : Step;

    private sealed record PickLengthUnit(int Unit) : Step;

    private sealed record TypeReorderPoint(int Tens) : Step;

    private sealed record ToggleInventoryType : Step;

    private sealed record PickStandardUnit(int Unit) : Step;

    private sealed record ConvertStandardUnit(int Unit, int Answer) : Step;

    private sealed record PickPurchasingUnit(int Unit) : Step;

    private sealed record AddSupplier(int Supplier, int Hundreds) : Step;

    private sealed record RemoveSupplier(int Row) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>The items' use cases as one item, Flour, in kilograms, with two suppliers to pick: answered at once.</summary>
    private sealed class InMemoryItems : IItemQueries, IItemEditor, ICategoryEditor, IUnitOfMeasureEditor, IStockQueries
    {
        private static readonly ItemDetail Flour = new(
            1, "Flour", null, null, 1, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, new DateTime(2026, 12, 9), []);

        private static readonly ItemChoices All = new(
            [],
            [new UnitOfMeasureDetail(1, "kilogram", "kg"), new UnitOfMeasureDetail(2, "sack", "sk"), new UnitOfMeasureDetail(3, "tray", "tr")],
            [new LocationDetail(1, "Warehouse", true, [])],
            [new Choice(1, "Mills Co", true), new Choice(2, "Dairy Farms", true)],
            ReceivingFields.Default);

        public Task<IReadOnlyList<ItemSummary>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ItemSummary>>([new ItemSummary(1, "Flour", null, null, "kg", 0m, true, null, Flour.UpdatedAt)]);

        public Task<ItemDetail> GetAsync(int id, CancellationToken cancellationToken) => Task.FromResult(Flour);

        public Task<ItemChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);


        public Task<IReadOnlyList<SupplierCatalogLine>> GetCatalogAsync(int supplierId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SupplierCatalogLine>>([]);

        public Task<int> SaveAsync(ItemSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task RenameAsync(ItemRename rename, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task MoveAsync(ItemMoves moves, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<CategoryDetail>> GetAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<CategoryDetail>>([]);

        public Task SaveAsync(LookupTableChanges<CategoryDetail> changes, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IReadOnlyList<UnitOfMeasureDetail>> ILookupTableEditor<UnitOfMeasureDetail>.GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult(All.Units);

        Task ILookupTableEditor<UnitOfMeasureDetail>.SaveAsync(LookupTableChanges<UnitOfMeasureDetail> changes, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken) => Task.FromResult(new ItemStock([], 0m));

        public Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StockCardLine>>([]);

        public Task<IReadOnlyList<ItemOrderLine>> GetOrderHistoryAsync(int itemId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ItemOrderLine>>([]);
    }
}
