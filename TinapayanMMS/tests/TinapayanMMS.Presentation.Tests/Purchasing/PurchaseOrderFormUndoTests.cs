using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Purchasing;

/// <summary>
/// A purchase order's form and its undo history, by CsCheck's random sequences with no database: lines added, their
/// quantities, units, prices and discounts typed, a discount made a percentage, VAT ticked, lines taken out, the supplier,
/// place and supplier's reference changed, Undo and Redo, beside a model of the history.
/// </summary>
public class PurchaseOrderFormUndoTests
{
    private static readonly Gen<Step> Steps = Gen.OneOf<Step>(
        Gen.Select(Gen.Int[0, 1], Gen.Int[1, 4]).Select((i, q) => (Step)new AddLine(i, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, q) => (Step)new TypeQuantity(r, q)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 4]).Select((r, p) => (Step)new TypePrice(r, p)),
        Gen.Int[0, 3].Select(r => (Step)new SwitchUnit(r)),
        Gen.Int[0, 3].Select(r => (Step)new RemoveLine(r)),
        Gen.Int[0, 1].Select(s => (Step)new PickSupplier(s)),
        Gen.Select(Gen.Int[0, 3], Gen.Int[0, 3]).Select((r, d) => (Step)new TypeDiscount(r, d)),
        Gen.Int[0, 3].Select(r => (Step)new FlipPercent(r)),
        Gen.Int[0, 2].Select(t => (Step)new PickScheme(t)),
        Gen.Int[0, 1].Select(l => (Step)new PickLocation(l)),
        Gen.Int[0, 2].Select(t => (Step)new TypeReference(t)),
        Gen.Const<Step>(new Undo()),
        Gen.Const<Step>(new Redo()));

    [Test]
    public Task The_form_stands_where_its_history_does_and_is_dirty_exactly_when_it_differs_from_what_was_saved() => UiThread.RunAsync(() =>
    {
        Steps.Array[0, 40].Sample(steps =>
        {
            using var view = Opened();
            var form = view.Form!;
            var model = new UndoModel<PurchaseOrderFormSnapshot>(form.Snapshot(), (a, b) => a.ShowsSameAs(b));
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
                var totals = form.Totals;
                (totals.Subtotal - totals.Discount).Should().Be(form.Lines.Sum(l => l.Amount ?? 0m), "the amounts are the lines' after discount");
                totals.Total.Should().Be(totals.Subtotal - totals.Discount + totals.Tax, "the total is the amounts with tax");
                totals.Tax.Should().Be(
                    decimal.Round((totals.Subtotal - totals.Discount) * (form.TaxingScheme?.Rate ?? 0m) / 100m, 2, MidpointRounding.AwayFromZero),
                    "the order's scheme taxes every line");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    private static void Apply(PurchaseOrderForm form, Step step)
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
            case TypePrice(var r, var price) when r < form.Lines.Count:
                form.Lines[r].UnitPrice = price * 100m;
                break;
            case SwitchUnit(var r) when r < form.Lines.Count:
                var line = form.Lines[r];
                line.Unit = form.UnitsFor(line).FirstOrDefault(u => u.Id != line.Unit?.Id) ?? line.Unit;
                break;
            case RemoveLine(var r) when r < form.Lines.Count:
                form.Lines.RemoveAt(r);
                break;
            case PickSupplier(var s) when form.Supplier != form.Choices.Suppliers[s]:
                form.Supplier = form.Choices.Suppliers[s];
                if (form.Choices.SchemeOfSupplier(form.Supplier!.Id) is { } theirs)
                {
                    form.TaxingScheme.Should().Be(theirs, "another supplier picked puts the order on their taxing scheme");
                }

                break;
            case TypeDiscount(var r, var discount) when r < form.Lines.Count:
                form.Lines[r].Discount = discount == 0 ? null : discount * 5m;
                break;
            case FlipPercent(var r) when r < form.Lines.Count:
                form.Lines[r].IsDiscountPercent = !form.Lines[r].IsDiscountPercent;
                break;
            case PickScheme(var t):
                form.TaxingScheme = t < form.Choices.TaxingSchemes.Count ? form.Choices.TaxingSchemes[t] : null;
                break;
            case PickLocation(var l):
                form.Location = form.Choices.Locations[l];
                break;
            case TypeReference(var t):
                form.SupplierReference = t == 0 ? string.Empty : $"Q-{t}";
                break;
        }
    }

    private static PurchaseOrdersState Opened()
    {
        var orders = new InMemoryOrders();
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "buyer", "Buyer", false, [new AreaRight(AccessArea.PurchaseOrders, true, true)]));
        var view = new PurchaseOrdersState(orders, orders, orders, user, new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
        view.LoadCommand.ExecuteAsync().IsCompleted.Should().BeTrue("the stand-ins answer at once");
        view.List.NewInList();
        return view;
    }

    private abstract record Step;

    private sealed record AddLine(int Item, int Quantity) : Step;

    private sealed record TypeQuantity(int Row, int Quantity) : Step;

    private sealed record TypePrice(int Row, int Hundreds) : Step;

    private sealed record SwitchUnit(int Row) : Step;

    private sealed record RemoveLine(int Row) : Step;

    private sealed record PickSupplier(int Supplier) : Step;

    private sealed record TypeDiscount(int Row, int Fives) : Step;

    private sealed record FlipPercent(int Row) : Step;

    private sealed record PickScheme(int Scheme) : Step;

    private sealed record PickLocation(int Location) : Step;

    private sealed record TypeReference(int Text) : Step;

    private sealed record Undo : Step;

    private sealed record Redo : Step;

    /// <summary>
    /// Purchasing's use cases with nothing saved: flour bought in sacks, sugar, two suppliers, one with a price and the other
    /// registered for VAT, two places, sugar's price last ordered at, and VAT at 12%.
    /// </summary>
    private sealed class InMemoryOrders : IPurchaseOrderQueries, IPurchaseOrderEditor, IPurchaseOrderStockEditor
    {
        private static readonly PurchasingChoices All = new(
            [
                new ReceivingItemChoice(1, "F1", "Flour", true, true, 90, 1, "A1", 1, 2, 25m, null, null),
                new ReceivingItemChoice(2, "S1", "Sugar", true, false, null, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg"), new UnitOfMeasureDetail(2, "sack", "sk")],
            [new Choice(1, "Mills Co", true), new Choice(2, "Sweet Co", true)],
            [new CatalogPrice(1, 1, 1250m, 25m, "MF-25")],
            [new LocationDetail(1, "Warehouse", true, ["A1"]), new LocationDetail(2, "Bakery store", true, [])],
            [new LastOrderedPrice(2, 68m)],
            [new TaxingSchemeDetail(1, "VAT", "VAT", 12m, true), new TaxingSchemeDetail(2, "No Tax", "Tax", 0m, true)],
            [new SupplierTaxingScheme(1, 2), new SupplierTaxingScheme(2, 1)],
            ReceivingFields.All);

        public Task<IReadOnlyList<PurchaseOrderSummary>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PurchaseOrderSummary>>([]);

        public Task<PurchaseOrderDetail> GetAsync(int id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PurchasingChoices> GetChoicesAsync(CancellationToken cancellationToken) => Task.FromResult(All);

        public Task<IReadOnlyList<ReorderLine>> ReorderAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ReorderLine>>([]);

        public Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken) => Task.FromResult(1);

        public Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<int>>([]);

        Task<PurchaseOrderStock> IPurchaseOrderStockEditor.GetAsync(int orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string> ReceiveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken) => Task.FromResult("RR-2026-0001");

        public Task<string> ReturnAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken) => Task.FromResult("RTV-2026-0001");
    }
}
