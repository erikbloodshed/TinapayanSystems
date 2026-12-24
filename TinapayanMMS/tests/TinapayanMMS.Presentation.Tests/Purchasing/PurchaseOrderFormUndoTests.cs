using AwesomeAssertions;
using CsCheck;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.ApplicationCore.Rules;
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
        Gen.Int[0, 2].Select(t => (Step)new PickVat(VatRules.Types[t])),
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
                var (net, rate, within) = (totals.Subtotal - totals.Discount, form.TaxingScheme?.Rate ?? 0m, form.VatType == VatType.Inclusive);
                (form.VatType == VatType.NoVat).Should().Be(rate == 0m, "VAT is what the scheme's rate says there is");
                totals.Total.Should().Be(within ? net : net + totals.Tax, "the total is the amounts with tax, added when it isn't in them");
                totals.Tax.Should().Be(decimal.Round(net * rate / (within ? 100m + rate : 100m), 2, MidpointRounding.AwayFromZero), "the order's scheme taxes every line");
            }
        }, threads: 1, iter: 200);
        return Task.CompletedTask;
    });

    [Test]
    public Task A_price_only_one_supplier_has_goes_as_another_is_picked_and_comes_back_with_them() => UiThread.RunAsync(() =>
    {
        var form = Opened().Form!;
        var line = form.NewLine();
        line.Item = form.Choices.Items[0];
        form.Lines.Add(line);
        line.UnitPrice.Should().BeNull("no supplier is picked, and it was never ordered");
        line.Discount = 20m;

        foreach (var (supplier, price) in new (int, decimal?)[] { (0, 1250m), (1, null), (0, 1250m) })
        {
            form.Supplier = form.Choices.Suppliers[supplier];
            line.UnitPrice.Should().Be(price);
            line.Discount.Should().Be(20m, "what was typed stays, a price known or not");
            line.IsFilled.Should().BeTrue();
        }

        // One given another item keeps to the same: none known for it with Sweet Co, theirs again with Mills Co.
        line.Item = form.Choices.Items[1];
        form.Supplier = form.Choices.Suppliers[1];
        line.Item = form.Choices.Items[0];
        line.UnitPrice.Should().BeNull();
        form.SaveCommand.ExecuteAsync().IsCompleted.Should().BeTrue("nothing is sent");
        form.ErrorMessage.Should().Be("Line 1: no price is known for Flour. Type its price, or 0 if it's free.");
        form.Supplier = form.Choices.Suppliers[0];
        line.UnitPrice.Should().Be(1250m);
        return Task.CompletedTask;
    });

    [Test]
    public Task An_amount_off_a_filled_in_price_goes_with_it_as_the_VAT_changes() => UiThread.RunAsync(() =>
    {
        var form = Opened().Form!;
        form.Supplier = form.Choices.Suppliers[0];
        var line = form.NewLine();
        line.Item = form.Choices.Items[0];
        line.Quantity = 1m;
        line.Discount = 125m;
        form.Lines.Add(line);
        var typed = form.NewLine();
        typed.Item = form.Choices.Items[0];
        typed.UnitPrice = 100m;
        typed.Discount = 10m;
        form.Lines.Add(typed);

        form.VatType = VatType.Exclusive;
        (line.UnitPrice, line.Discount, form.Total).Should().Be((1116.0714m, 111.6071m, 1125m), "it's worth what it was");
        form.VatType = VatType.Inclusive;
        (line.UnitPrice, decimal.Round(line.Discount!.Value, 2), form.Total).Should().Be((1250m, 125m, 1125m));
        (typed.UnitPrice, typed.Discount).Should().Be((100m, 10m));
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
                form.TaxingScheme.Should().Be(form.Choices.SchemeOfSupplier(form.Supplier!.Id), "another supplier picked puts the order on their taxing scheme");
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
            case PickVat(var vat):
                form.VatType = vat;
                form.VatType.Should().Be(vat);
                break;
        }
    }

    private static PurchaseOrdersState Opened()
    {
        var orders = new InMemoryOrders();
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "buyer", "Buyer", false, [new AreaRight(AccessArea.PurchaseOrders, true, true)]));
        var view = new PurchaseOrdersState(orders, new PurchaseOrderEditors(orders, orders, null!), user, new InMemoryViewStateStore(), new TestClock(new DateTime(2026, 12, 9)), new LoggerConfiguration().CreateLogger());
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
    private sealed record PickVat(VatType Type) : Step;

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
                new ReceivingItemChoice(1, "Flour", true, 1, "A1", 1, 2, 25m, null, null),
                new ReceivingItemChoice(2, "Sugar", true, null, string.Empty, 1, null, null, null, null),
            ],
            [new UnitOfMeasureDetail(1, "kilogram", "kg"), new UnitOfMeasureDetail(2, "sack", "sk")],
            [new Choice(1, "Mills Co", true), new Choice(2, "Sweet Co", true)],
            [new CatalogPrice(1, 1, 1250m, 25m)],
            [new LocationDetail(1, "Warehouse", true, ["A1"]), new LocationDetail(2, "Bakery store", true, [])],
            [new LastOrderedPrice(2, 68m)],
            [new TaxingSchemeDetail(1, "VAT", "VAT", 12m, true), new TaxingSchemeDetail(2, "No Tax", "Tax", 0m, true)],
            [new SupplierTaxingScheme(1, 2), new SupplierTaxingScheme(2, 1)],
            new ReceivingFields(Sublocation: true),
            AllowsNegativeStock: false);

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

    }
}
