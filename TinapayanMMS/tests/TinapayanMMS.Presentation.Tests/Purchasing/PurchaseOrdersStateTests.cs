using System.Globalization;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Purchasing;

/// <summary>The Purchase Orders view, Reorder Stock and a receipt filled from an order, over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchaseOrdersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public async Task An_order_stored_at_a_step_from_before_reads_as_it_is_now()
    {
        // A server from before numbered and opened an order on Place: one it still sends as a draft is open, not cancelled.
        (PurchaseOrdersState.StepText(PurchaseOrderStatus.Draft), PurchaseOrdersState.StepText(PurchaseOrderStatus.Approved), PurchaseOrdersState.StepText(PurchaseOrderStatus.Declined))
            .Should().Be(("Open", "Open", "Cancelled"));
        (PurchaseOrdersState.StepText(PurchaseOrderStatus.PartlyReceived), PurchaseOrdersState.StepText(PurchaseOrderStatus.PartlyReceived, allIn: true))
            .Should().Be(("Partly received", "All received"));
        await Task.CompletedTask;
    }

    [Test]
    public Task A_new_orders_line_starts_at_the_suppliers_last_price_and_Save_numbers_it_open_to_receive() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var buyerView = await ViewAsync(buyer, w.BuyerUser);

        await buyerView.List.NewFormCommand.ExecuteAsync();
        var form = buyerView.Form!;
        form.Supplier = form.Choices.Suppliers.Single();
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        (line.Unit?.Abbreviation, line.UnitPrice).Should().Be(("sk", (decimal?)1250m));
        line.Quantity = 4m;
        form.Total.Should().Be(5000m);
        (form.ShowsReceiveTab, form.ReceiveNotYetText).Should().Be((false, "Goods are received here once the order is saved."));
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("PO-2026-0001 saved.");
        (form.Number, form.Status, form.StatusText, form.CanEditOrder).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Placed, "Open", true));
        (form.ShowsReceiveTab, form.CanReceive, form.ReceiveNotYetText).Should().Be((true, true, (string?)null));
        buyerView.List.Rows.Should().ContainSingle().Which.Entry.Status.Should().Be("Open");
        buyerView.Form!.DeleteCommand.CanExecute().Should().BeFalse("only an administrator deletes a numbered order");

        // The order changed and a line typed to receive: one Save keeps both, the order first.
        await form.AutoFillCommand.ExecuteAsync();
        form.Lines.Single().Quantity = 5m;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (form.HasUnsavedChanges, form.Lines.Single().Quantity, form.ReceiveLines.Single().Quantity).Should().Be((false, (decimal?)5m, (decimal?)4m));

        // The row taken off again and saved: nothing has come in on the order, so an administrator can still delete it.
        form.SelectedReceiveLine = form.ReceiveLines.Single();
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines.Should().BeEmpty();

        var adminUser = await SeedUserAsync("admin", isAdministrator: true);
        using var admin = UseCasesAs(adminUser);
        using var adminView = await ViewAsync(admin, Signed(adminUser));
        adminView.OpenRecord(form.EditingId);
        await Settle.UntilAsync(adminView.Form!, () => adminView.Form!.AreDetailsReady && adminView.Form.EditingId == form.EditingId);
        string? asked = null;
        using var _ = adminView.ConfirmDelete.RegisterHandler(question =>
        {
            asked = question.Input;
            question.SetOutput(true);
        });
        var adminForm = adminView.Form!;
        adminForm.DeleteCommand.CanExecute().Should().BeTrue("nothing has come against it");
        await adminForm.DeleteCommand.ExecuteAsync();
        adminForm.ErrorMessage.Should().BeNull();

        asked.Should().Be("Delete PO-2026-0001? Its unsaved receipts go with it. This cannot be undone.");
        adminView.List.Rows.Should().BeEmpty("the order is gone, and its row with it");
        adminView.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task A_supplier_on_VAT_puts_the_order_on_it_its_line_is_discounted_and_saved_and_Copy_starts_a_new_draft_like_it() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var mills = (await UseCase<ISupplierEditor>(buyer).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);
        await using (var db = CreateDbContext())
        {
            // What a sack last cost, the VAT in it (docs/adr/0053): 1,250 on this supplier's orders, which add it on top.
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.LastPrice, 1400m), Cancellation);
        }

        using var view = await ViewAsync(buyer, w.BuyerUser);

        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        form.Supplier = form.Choices.Suppliers.Single();
        (form.TaxingScheme?.Name, form.TaxText).Should().Be(("VAT", "VAT 12%"), "Mills Co's orders start on VAT");
        line.Quantity = 4m;
        line.Discount = 50m;
        line.Unit = form.Choices.Units.Single(u => u.Abbreviation == "kg");
        (line.UnitPrice, line.Discount).Should().Be(((decimal?)50m, (decimal?)2m), "a kilogram is a 25th of a sack, its discount off each unit too");
        line.Item = null;
        line.Item = form.Choices.Items.Single();
        (line.Unit!.Abbreviation, line.UnitPrice, line.Discount).Should().Be(("sk", (decimal?)1250m, (decimal?)null),
            "an item picked again starts at its own unit and price, and the amount off the last one does not carry over");
        line.UnitPrice = 1300m;
        line.Unit = form.Choices.Units.Single(u => u.Abbreviation == "kg");
        line.UnitPrice.Should().Be(52m, "a price typed is the same one, of another unit");
        line.Item = null;
        line.Item = form.Choices.Items.Single();
        Pick(form, VatType.NoVat);
        line.UnitPrice.Should().Be(1400m, "filled in, it is what was paid, on an order that adds none");
        Pick(form, VatType.Exclusive);
        line.UnitPrice.Should().Be(1250m, "the VAT is not charged twice");
        line.Unit = form.Choices.Units.Single(u => u.Abbreviation == "sk");
        line.Discount = 10m;
        line.IsDiscountPercent = true;
        form.Totals.Should().Be(new OrderTotals(5000m, 500m, 540m, 5040m));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(form.EditingId, Cancellation);
        (saved.TaxingSchemeId, saved.TaxName, saved.TaxRate, saved.LocationId, saved.Lines.Single().Discount)
            .Should().Be(((int?)TaxingScheme.VatId, "VAT", 12m, (int?)null, 10m));

        await form.CopyCommand.ExecuteAsync();
        var copy = view.Form!;
        (copy.EditingId, copy.HasUnsavedChanges, copy.Supplier?.Name).Should().Be((0, true, "Mills Co"));
        copy.Lines.Single().Should().Match<PurchaseOrderLineRow>(l => l.LineId == 0 && l.Quantity == 4m && l.Discount == 10m && l.IsDiscountPercent);
        (copy.TaxingScheme?.Id, copy.Total).Should().Be(((int?)TaxingScheme.VatId, 5040m), "the copy keeps the order's taxing scheme");

        Pick(copy, VatType.NoVat);
        (copy.TaxText, copy.Total).Should().Be(("No VAT", 4500m));
        copy.VatType.Should().Be(VatType.NoVat);
        Pick(copy, VatType.Inclusive);
        (copy.TaxingScheme?.Name, copy.TaxText, copy.Totals).Should().Be(("VAT", "Includes VAT 12%", new OrderTotals(5000m, 500m, 482.14m, 4500m)),
            "the scheme says the rate, and VAT is in the prices");
        copy.PriceFor(copy.Choices.Items.Single(), copy.Lines.Single().Unit).Should().Be(1400m, "what they were paid, as this order's prices have VAT in them");
        await copy.SaveCommand.ExecuteAsync();
        copy.ErrorMessage.Should().BeNull();
        (await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(copy.EditingId, Cancellation)).VatType.Should().Be(VatType.Inclusive);
        Pick(copy, VatType.NoVat);
        (copy.TaxingScheme, copy.Total, copy.HasUnsavedChanges).Should().Be(((TaxingSchemeDetail?)null, 4500m, true));
    });

    [Test]
    public Task A_completed_order_keeps_its_tax_on_the_screen_when_its_scheme_is_given_no_rate() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        var opened = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, opened.UpdatedAt, "Enough"), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.Status == PurchaseOrderStatus.ClosedShort);
        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        var vat = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.VatId);

        await schemes.SaveAsync(new([], [vat with { Rate = 0m }], []), Cancellation);
        await view.LoadCommand.ExecuteAsync();

        (view.Form!.VatType, view.Form.TaxText, view.Form.Total, view.Form.HasUnsavedChanges).Should().Be((VatType.Exclusive, "VAT 12%", 5600m, false));
        Pick(view.Form, VatType.Inclusive);
        (view.Form.TaxingScheme?.Id, view.Form.TaxText, view.Form.Total, view.Form.ErrorMessage).Should().Be(
            ((int?)TaxingScheme.VatId, "Includes VAT 12%", 5000m, (string?)null), "it keeps its rate, whatever its scheme's is now");
    });

    [Test]
    public Task A_received_order_saved_at_no_rate_is_put_on_VAT_at_the_rate_its_scheme_has_since() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var suppliers = UseCase<ISupplierEditor>(buyer);
        var mills = (await suppliers.ListAsync(Cancellation)).Single();
        await suppliers.SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);
        await suppliers.SaveAsync(new SupplierSaveRequest(mills with { Id = 0, Name = "Bakers Supply", TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        await RateAsync(buyer, 0m);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        var placed = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(
            id, [Came(w.Flour, w.Sack, 1m) with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = new DateOnly(2026, 12, 9) }], placed.UpdatedAt), Cancellation);
        await RateAsync(buyer, 12m);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Status == PurchaseOrderStatus.PartlyReceived);
        (form.VatType, form.Total, form.HasUnsavedChanges).Should().Be((VatType.NoVat, 5000m, false), "it keeps the 0 it was saved at until it is put on VAT");

        ((IUndoRecorder)form).AsUndoStep(() => Pick(form, VatType.Exclusive));

        (form.ErrorMessage, form.TaxingScheme?.Id, form.VatType, form.Total, form.HasUnsavedChanges).Should().Be(((string?)null, (int?)TaxingScheme.VatId, VatType.Exclusive, 5600m, true));
        await form.UndoCommand.ExecuteAsync();
        (form.VatType, form.HasUnsavedChanges).Should().Be((VatType.NoVat, false));
        await form.RedoCommand.ExecuteAsync();
        form.VatType.Should().Be(VatType.Exclusive);
        foreach (var name in (string[])["Bakers Supply", "Mills Co", "Bakers Supply"])
        {
            form.Supplier = form.Choices.Suppliers.Single(c => c.Name == name);
            (form.VatType, form.Total).Should().Be((VatType.Exclusive, 5600m), "both are on VAT");
        }

        Pick(form, VatType.NoVat);
        form.VatType.Should().Be(VatType.NoVat);
        Pick(form, VatType.Exclusive);
        (form.VatType, form.Total).Should().Be((VatType.Exclusive, 5600m), "picked again, it is charged at its rate now");

        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (saved.TaxingSchemeId, saved.TaxRate, form.VatType, form.HasUnsavedChanges).Should().Be(((int?)TaxingScheme.VatId, 12m, VatType.Exclusive, false));
    });

    [Test]
    public Task Prices_filled_in_follow_their_schemes_rate_as_its_changed_with_the_order_open() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Supplier = form.Choices.Suppliers.Single(c => c.Id == w.Mills);
        Pick(form, VatType.Exclusive);
        foreach (var typed in new decimal?[] { null, 1000m })
        {
            var line = form.NewLine();
            line.Item = form.Choices.Items.Single(i => i.Id == w.Flour);
            line.Quantity = 1m;
            form.Lines.Add(line);
            line.UnitPrice = typed ?? line.UnitPrice;
        }

        form.Lines[0].Discount = 100m;
        ((IUndoRecorder)form).AsUndoStep(() => form.Remarks = "Rush");
        IEnumerable<(decimal?, decimal?)> Prices() => form.Lines.Where(l => !l.IsBlank).Select(l => (l.UnitPrice, l.Discount));
        Prices().Should().Equal((1116.0714m, 100m), (1000m, null));

        await RateAsync(buyer, 25m);
        await view.LoadCommand.ExecuteAsync();

        Prices().Should().Equal([(1000m, 89.6m), (1000m, null)], "1,250 is paid for it at any rate");
        await form.UndoCommand.ExecuteAsync();
        form.Remarks.Should().BeEmpty();
        Prices().Should().Equal([(1000m, 89.6m), (1000m, null)], "no step puts the old rate's price back");

        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        await schemes.SaveAsync(new([], [], [TaxingScheme.VatId]), Cancellation);
        await view.LoadCommand.ExecuteAsync();
        (form.TaxingScheme, form.VatType).Should().Be(((TaxingSchemeDetail?)null, VatType.NoVat));
        Prices().Should().Equal([(1250m, 112m), (1000m, null)], "a scheme deleted charges nothing");
    });

    // The order's VAT picked, of the business's one scheme with a rate.
    private static void Pick(PurchaseOrderForm form, VatType type) => form.Vat = form.VatChoices.Single(c => c.Type == type);

    [Test]
    public Task The_VAT_box_offers_No_VAT_and_each_scheme_in_use_with_a_rate_in_the_prices_or_on_top() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        IEnumerable<string> Offered() => form.VatChoices.Select(c => c.Name);
        async Task SaveAsync(TaxingSchemeDetail[] added, TaxingSchemeDetail[] changed)
        {
            await schemes.SaveAsync(new(added, changed, []), Cancellation);
            await view.LoadCommand.ExecuteAsync();
        }

        Offered().Should().Equal(["No VAT", "VAT 12% Inclusive", "VAT 12% Exclusive"], "No Tax charges none, as No VAT says");
        form.Vat.Name.Should().Be("No VAT", "no supplier is picked");

        await SaveAsync([new(0, "Zone", "VAT", 5m, true), new(0, "Imported", "VAT", 12m, true)], []);
        Offered().Should().BeEquivalentTo(
            "No VAT", "VAT 5% Inclusive", "VAT 5% Exclusive", "VAT 12% Inclusive (VAT)", "VAT 12% Exclusive (VAT)", "VAT 12% Inclusive (Imported)", "VAT 12% Exclusive (Imported)");
        form.Vat = form.VatChoices.Single(c => c.Name == "VAT 5% Inclusive");
        (form.TaxingScheme?.Name, form.VatType, form.TaxText).Should().Be(("Zone", VatType.Inclusive, "Includes VAT 5%"));

        var saved = await schemes.GetAllAsync(Cancellation);
        await SaveAsync([], [.. saved.Where(t => t.Rate > 0m).Select(t => t with { IsActive = false })]);
        Offered().Should().Equal(["No VAT", "VAT 5% Inclusive", "VAT 5% Exclusive"], "the one it has stays, out of use");
        form.Vat.Name.Should().Be("VAT 5% Inclusive");
        form.Vat = form.VatChoices[0];
        Offered().Should().Equal("No VAT");
        form.TaxingScheme.Should().BeNull();
    });

    [Test]
    public Task An_order_on_a_scheme_that_charges_nothing_reads_No_VAT_and_is_no_change_to_save() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.NoTaxId }, null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.EditingId == id);

        form.Vat.Name.Should().Be("No VAT");
        form.Vat = form.VatChoices[0];
        (form.TaxingScheme?.Id, form.HasUnsavedChanges).Should().Be(((int?)TaxingScheme.NoTaxId, false));
    });

    [Test]
    public Task A_cancelled_order_reads_the_VAT_it_was_saved_at() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(id, saved.UpdatedAt, "Not needed"), Cancellation);
        await RateAsync(buyer, 10m);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Status == PurchaseOrderStatus.Cancelled);

        form.Vat.Name.Should().Be("VAT 12% Exclusive");
        form.VatChoices.Select(c => c.Name).Should().Equal(["No VAT", "VAT 12% Inclusive", "VAT 12% Exclusive"], "No Tax is not charged at its rate");
    });

    private static async Task RateAsync(ServiceProvider buyer, decimal rate)
    {
        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        var vat = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.VatId);
        await schemes.SaveAsync(new([], [vat with { Rate = rate }], []), Cancellation);
    }

    [Test]
    public Task An_open_order_follows_its_schemes_rate_from_none_and_back() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        async Task RateAsync(decimal rate)
        {
            var vat = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.VatId);
            await schemes.SaveAsync(new([], [vat with { Rate = rate }], []), Cancellation);
        }

        await RateAsync(0m);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.EditingId == id);
        form.VatType.Should().Be(VatType.NoVat);

        await RateAsync(12m);
        await view.LoadCommand.ExecuteAsync();
        (form.VatType, form.Total, form.HasUnsavedChanges).Should().Be((VatType.Exclusive, 5600m, false));
        form.Remarks = "Rush";
        await form.SaveCommand.ExecuteAsync();
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (saved.TaxingSchemeId, saved.TaxRate).Should().Be(((int?)TaxingScheme.VatId, 12m));

        await RateAsync(0m);
        await view.LoadCommand.ExecuteAsync();
        (form.VatType, form.TaxText, form.Total).Should().Be((VatType.NoVat, "No VAT", 5000m));
    });

    [Test]
    public Task A_price_filled_in_before_the_supplier_is_worked_out_for_their_VAT_and_a_typed_one_stays() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1120m)]) { TaxingSchemeId = TaxingScheme.VatId, VatType = VatType.Inclusive }, null), Cancellation);
        await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        foreach (var typed in new decimal?[] { null, 1200m })
        {
            var line = form.NewLine();
            line.Item = form.Choices.Items.Single(i => i.Id == w.Flour);
            form.Lines.Add(line);
            line.UnitPrice.Should().Be(1120m, "as last ordered from anyone, the order having no VAT yet");
            line.UnitPrice = typed ?? line.UnitPrice;
        }

        form.Supplier = form.Choices.Suppliers.Single(c => c.Name == "Bakers Supply");

        form.VatType.Should().Be(VatType.Exclusive);
        form.Lines.Where(l => !l.IsBlank).Select(l => l.UnitPrice).Should().Equal(1000m, 1200m);
    });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task A_supplier_with_no_price_starts_at_what_was_last_paid_anyone_whichever_of_them_has_VAT(bool lastHadVat) => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        foreach (var (name, scheme) in new[] { ("Bakers Supply", (int?)TaxingScheme.VatId), ("Farm", null) })
        {
            await UseCase<ISupplierEditor>(buyer).SaveAsync(
                new SupplierSaveRequest(new(0, name, null, null, null, null, null, null, null, null, true, null) { TaxingSchemeId = scheme }, null), Cancellation);
        }

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, string.Empty, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1000m)])
            { TaxingSchemeId = lastHadVat ? TaxingScheme.VatId : null, VatType = lastHadVat ? VatType.Exclusive : VatType.NoVat }, null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single(i => i.Id == w.Flour);
        form.Lines.Add(line);
        decimal? With(string supplier)
        {
            form.Supplier = form.Choices.Suppliers.Single(c => c.Name == supplier);
            return line.UnitPrice;
        }

        (line.UnitPrice, With("Farm"), With("Bakers Supply"), With("Farm")).Should().Be(
            lastHadVat ? (1120m, 1120m, 1000m, 1120m) : (1000m, 1000m, 892.8571m, 1000m), "one costs as much on either's order, any VAT in it");
    });

    [Test]
    public Task Another_supplier_on_the_same_VAT_brings_their_prices_and_what_was_typed_or_saved_stays() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var suppliers = UseCase<ISupplierEditor>(buyer);
        async Task<int> SupplierAsync(string name) =>
            await suppliers.SaveAsync(new SupplierSaveRequest(new(0, name, null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var bakers = await SupplierAsync("Bakers Supply");
        var farm = await SupplierAsync("Farm");
        foreach (var (supplier, price) in new[] { (w.Mills, 1250m), (bakers, 1300m) })
        {
            var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
                0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), supplier, null, null, null, 0, null, null,
                [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 1m, price)]), null), Cancellation);
            var placed = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
            await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(
                id, [Came(w.Flour, w.Sack, 1m) with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = new DateOnly(2026, 12, 9) }], placed.UpdatedAt), Cancellation);
        }

        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        void Pick(int supplier) => form.Supplier = form.Choices.Suppliers.Single(c => c.Id == supplier);
        IEnumerable<decimal?> Prices() => form.Lines.Where(l => !l.IsBlank).Select(l => l.UnitPrice);
        Pick(w.Mills);
        foreach (var typed in new decimal?[] { null, 1200m })
        {
            var line = form.NewLine();
            line.Item = form.Choices.Items.Single(i => i.Id == w.Flour);
            line.Quantity = 1m;
            form.Lines.Add(line);
            line.UnitPrice = typed ?? line.UnitPrice;
        }

        Prices().Should().Equal(1250m, 1200m);
        Pick(bakers);
        Prices().Should().Equal([1300m, 1200m], "the one filled in is Bakers Supply's now");
        Pick(w.Mills);
        Prices().Should().Equal(1250m, 1200m);
        Pick(farm);
        Prices().Should().Equal([1300m, 1200m], "Farm has no price, so it is as last ordered from anyone");

        Pick(w.Mills);
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        Pick(bakers);
        Prices().Should().Equal([1250m, 1200m], "a saved line keeps its price");
    });

    [Test]
    public Task An_order_saved_as_a_draft_before_is_numbered_by_Save_with_nothing_typed() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);
        await using (var db = CreateDbContext())
        {
            // As a server from before left it: a draft, waiting to be submitted, approved and placed.
            await db.PurchaseOrders.Where(o => o.Id == id).ExecuteUpdateAsync(set => set.SetProperty(o => o.Status, PurchaseOrderStatus.Draft).SetProperty(o => o.Number, (string?)null), Cancellation);
        }

        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady);
        (form.Number, form.StatusText, form.SaveCommand.CanExecute()).Should().Be(((string?)null, "Open", true), "Save numbers it, typed into or not");

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Number, form.ShowsReceiveTab, form.CanReceive).Should().Be(("PO-2026-0002", true, true));
    });

    [Test]
    public Task The_Receive_tabs_rows_are_saved_into_stock_each_on_its_own_day_and_delivery_receipt() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null) { TaxingSchemeId = TaxingScheme.NoTaxId }, null), Cancellation);
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        var (first, second) = (form.ReceiveLines[0], form.ReceiveLines[1]);
        string Price(decimal price) => price.ToString("#,0.00", CultureInfo.CurrentCulture);
        form.OrderLineChoices.Select(c => c.Text).Should().Equal([$"Flour · 4 sk at {Price(1250m)}", $"Flour · 2 sk at {Price(1250m)}"], "an item on two lines says which is which");
        form.Lines[1].Discount = 5m;
        form.OrderLineOf(second)!.Text.Should().Be($"Flour · 2 sk at {Price(1250m)} less {Price(5m)}");
        form.Lines[1].IsDiscountPercent = true;
        form.OrderLineOf(second)!.Text.Should().Be($"Flour · 2 sk at {Price(1250m)} less 5 %");
        (form.Lines[1].Discount, form.Lines[1].IsDiscountPercent) = (null, false);
        (first.Quantity, first.OrderLineId, first.ReceivedOn, second.Quantity).Should().Be(
            ((decimal?)4m, (int?)form.Lines[0].LineId, (DateOnly?)new DateOnly(2026, 12, 9), (decimal?)2m), "Auto Fill dates each row today");
        // An empty row is drawn before the rows above it are typed (the table's ten are made at once), and dated as it's typed into.
        var drawnBefore = form.NewReceiveLine();
        first.Quantity = 3m;
        first.ReceivedOn = new DateOnly(2026, 12, 8);
        first.Reference = "DR-88";
        second.ReceivedOn = new DateOnly(2026, 12, 7);
        (drawnBefore.ReceivedOn, drawnBefore.Reference).Should().Be(((DateOnly?)null, string.Empty), "an empty row shows no day or DR");
        drawnBefore.Quantity = 1m;
        (drawnBefore.ReceivedOn, drawnBefore.Reference).Should().Be(((DateOnly?)new DateOnly(2026, 12, 7), string.Empty),
            "a new row starts on the day of the row above, as it is when it is typed into");
        second.ReceivedOn = new DateOnly(2027, 12, 7);
        var underOneToCome = form.NewReceiveLine();
        underOneToCome.Quantity = 1m;
        underOneToCome.ReceivedOn.Should().Be(new DateOnly(2026, 12, 9), "a day well ahead is not taken: Save refuses it");
        second.ReceivedOn = new DateOnly(2026, 12, 10);
        var underTomorrow = form.NewReceiveLine();
        underTomorrow.Quantity = 1m;
        underTomorrow.ReceivedOn.Should().Be(new DateOnly(2026, 12, 10), "MMS Server's day can be the one after this computer's, so Save judges it");
        second.ReceivedOn = new DateOnly(2026, 12, 7);

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("PO-2026-0001 receipts saved.");
        form.ReceiveLines.Select(l => (l.Quantity, l.ReceivedOn, l.Reference)).Should().Equal(
            [((decimal?)3m, (DateOnly?)new DateOnly(2026, 12, 8), "DR-88"), (2m, new DateOnly(2026, 12, 7), string.Empty)],
            "each row keeps its own day and the supplier's DR");
        (form.HasUnsavedChanges, form.ReceivedTextOf(form.Lines[0]), form.ReceivedTextOf(form.Lines[1])).Should().Be((false, "3 of 4", "2 of 2"));
        (form.Status, form.ReceivedOfOrderText).Should().Be((PurchaseOrderStatus.PartlyReceived, "Received 83% of the order"));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(125m);

        // A row taken off and saved takes its goods back out of stock.
        form.SelectedReceiveLine = form.ReceiveLines[1];
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.ReceiveLines.Count, form.ReceivedTextOf(form.Lines[1])).Should().Be((1, "0 of 2"));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);

        // What came keeps its line on the order, and the order is still edited (docs/adr/0043).
        (form.CanEditOrder, form.HasCome(form.Lines[0]), form.HasCome(form.Lines[1])).Should().Be((true, true, false));
        form.SelectedLine = form.Lines[0];
        form.RemoveLineCommand.CanExecute().Should().BeFalse("goods came in on it");
    });

    [Test]
    public Task Until_its_completed_another_supplier_puts_an_order_on_their_VAT_or_on_none_even_once_goods_came() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var suppliers = UseCase<ISupplierEditor>(buyer);
        var mills = (await suppliers.ListAsync(Cancellation)).Single();
        await suppliers.SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);
        var farm = await suppliers.SaveAsync(new SupplierSaveRequest(new(0, "Farm", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var orders = UseCase<IPurchaseOrderQueries>(buyer);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        var placed = await orders.GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(
            id, [Came(w.Flour, w.Sack, 1m) with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = new DateOnly(2026, 12, 9) }], placed.UpdatedAt), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Status == PurchaseOrderStatus.PartlyReceived);
        async Task<decimal?> PriceAsync(int supplier) =>
            (await UseCase<IItemQueries>(buyer).GetCatalogAsync(supplier, Cancellation)).SingleOrDefault(p => p.ItemId == w.Flour)?.LastPrice;

        form.Supplier = form.Choices.Suppliers.Single(c => c.Id == farm);
        (form.TaxingScheme, form.VatType, form.Total).Should().Be(((TaxingSchemeDetail?)null, VatType.NoVat, 5000m));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var switched = await orders.GetAsync(id, Cancellation);
        (switched.TaxingSchemeId, switched.TaxRate, switched.Lines.Single().UnitPrice).Should().Be(((int?)null, 0m, 1250m));
        (await PriceAsync(farm)).Should().Be(1250m, "Farm charges no VAT");

        form.Supplier = form.Choices.Suppliers.Single(c => c.Id == w.Mills);
        (form.TaxingScheme?.Id, form.VatType, form.Total).Should().Be(((int?)TaxingScheme.VatId, VatType.Exclusive, 5600m));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (await PriceAsync(w.Mills)).Should().Be(1400m);
        (await PriceAsync(farm)).Should().BeNull();
    });

    [Test]
    public Task A_completed_order_shows_the_tax_it_was_saved_at_after_its_schemes_rate_changes() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, saved.UpdatedAt, "Not needed after all"), Cancellation);
        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        var vat = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.VatId);
        await schemes.SaveAsync(new([], [vat with { Rate = 10m }], []), Cancellation);
        await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null) { TaxingSchemeId = TaxingScheme.NoTaxId }, null), Cancellation);

        var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Status == PurchaseOrderStatus.ClosedShort);

        (form.CanEditOrder, form.TaxText).Should().Be((true, "VAT 12%"), "a completed order is settled at the rate it was saved at");
        form.VatChoices.Select(c => c.Name).Should().Equal(["No VAT", "VAT 12% Inclusive", "VAT 12% Exclusive"], "its scheme is offered at the rate it keeps, not at 10%");
        form.Vat.Name.Should().Be("VAT 12% Exclusive");
        form.Supplier = form.Choices.Suppliers.Single(c => c.Name == "Bakers Supply");
        (form.TaxingScheme?.Id, form.TaxText).Should().Be((TaxingScheme.VatId, "VAT 12%"), "correcting a completed order's supplier leaves its tax as it is, nothing having come");
    });

    [Test]
    public Task A_row_typed_in_half_is_refused_by_its_place_in_the_table_and_nothing_is_saved() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        var halfTyped = form.NewReceiveLine();
        form.ReceiveLines.Add(halfTyped);
        halfTyped.Quantity = 5m;

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("Line 3: select the line of PO-2026-0001 it brings in.");
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(form.EditingId, Cancellation)).Received.Should().BeEmpty("the save was refused whole");
        form.ReceiveLines.Should().HaveCount(3, "what is typed stays as it is");

        form.SelectedReceiveLine = halfTyped;
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.StatusText).Should().Be((PurchaseOrderStatus.PartlyReceived, "All received"));
        using var listed = await ViewAsync(buyer, w.BuyerUser);
        listed.List.Rows.Single().Entry.Status.Should().Be("All received", "the list says what the form does");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(150m);
    });

    [Test]
    public Task The_tabs_lights_go_red_yellow_green_as_the_order_goes_and_what_came_keeps_its_light_once_its_reopened() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        (view.Form!.OrderLight, view.Form.ReceiveLight).Should().Be((TabLight.Red, TabLight.Red), "nothing is ordered yet");
        var form = await OpenTwoLinesAsync(w);
        (form.OrderLight, form.ReceiveLight).Should().Be((TabLight.Green, TabLight.Red));

        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLight.Should().Be(TabLight.Yellow, "goods are coming in on it");
        await form.SaveCommand.ExecuteAsync();
        form.ReceiveLight.Should().Be(TabLight.Yellow, "goods came in on it");
        using (form.AskReason.RegisterHandler(q => q.SetOutput("Mill closed")))
        {
            await form.CompleteCommand.ExecuteAsync();
        }

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.ReceiveLight).Should().Be((PurchaseOrderStatus.Received, TabLight.Green), "everything came, and it is completed");
        using (form.ConfirmDelete.RegisterHandler(q => q.SetOutput(true)))
        {
            await form.ReopenCommand.ExecuteAsync();
        }

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.ReceiveLight).Should().Be((PurchaseOrderStatus.PartlyReceived, TabLight.Yellow), "reopening leaves what came (docs/adr/0045)");
        form.SelectedLine = form.Lines[0];
        (form.ReceiveLines.Count, form.Lines.All(form.HasCome), form.RemoveLineCommand.CanExecute()).Should().Be((2, true, false),
            "what came keeps its lines: each is taken off the Receive tab first");
    });

    [Test]
    public Task A_cancelled_order_is_reopened_after_a_question_and_is_open_again() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        (form.CanReopen, form.ReopenCommand.CanExecute()).Should().Be((false, false), "an open order is not reopened");
        using (form.AskReason.RegisterHandler(q => q.SetOutput("Bought elsewhere")))
        {
            await form.CancelOrderCommand.ExecuteAsync();
        }

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.CanEditOrder, form.CanReceive, form.CanReopen, form.ReopenCommand.CanExecute()).Should().Be(
            (PurchaseOrderStatus.Cancelled, false, false, true, true));
        string? asked = null;
        using (form.ConfirmDelete.RegisterHandler(q =>
        {
            asked = q.Input;
            q.SetOutput(true);
        }))
        {
            await form.ReopenCommand.ExecuteAsync();
        }

        asked.Should().Be("Reopen PO-2026-0001? It can receive goods again.");
        form.ErrorMessage.Should().BeNull();
        (form.Status, form.CanEditOrder, form.CanReceive, form.CanCancel, form.CanReopen).Should().Be((PurchaseOrderStatus.Placed, true, true, true, false));
    });

    [Test]
    public Task Receive_Everything_brings_in_all_still_to_come_today_and_completes_the_order() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        form.ReceiveEverythingCommand.CanExecute().Should().BeTrue();
        string? asked = null;
        using (form.ConfirmDelete.RegisterHandler(q =>
        {
            asked = q.Input;
            q.SetOutput(true);
        }))
        {
            await form.ReceiveEverythingCommand.ExecuteAsync();
        }

        asked.Should().Be("Receive the full balance of PO-2026-0001 today and complete it?");
        form.ErrorMessage.Should().BeNull();
        (form.Status, form.SuccessMessage).Should().Be((PurchaseOrderStatus.Received, "PO-2026-0001 received in full and completed."));
        form.ReceiveLines.Select(l => (l.Quantity, l.ReceivedOn)).Should().Equal(
            [((decimal?)4m, (DateOnly?)new DateOnly(2026, 12, 9)), (2m, new DateOnly(2026, 12, 9))]);
        form.ReceiveEverythingCommand.CanExecute().Should().BeFalse("everything has come");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(150m);
    });

    [Test]
    public Task A_row_starts_where_its_item_is_kept_and_an_older_orders_place_and_reference_stay_as_saved() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<ILocationEditor>(buyer).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(buyer).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var yeast = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Yeast", null, null, w.Sack, null, null, null, null, null, null, null, null, chiller, "C1", null, true, null, null, []), null), Cancellation);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, yeast, w.Sack, 4m, 50m), new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)],
            Location.WarehouseId, "Q-77"), null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);

        await form.AutoFillCommand.ExecuteAsync();

        form.ReceiveLines.Select(l => (l.Location!.Id, l.Sublocation)).Should().Equal([(chiller, "C1"), (Location.WarehouseId, string.Empty)]);

        form.Remarks = "Rush";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (saved!.Remarks, saved.LocationId, saved.SupplierReference).Should().Be(("Rush", (int?)Location.WarehouseId, "Q-77"));
    });

    [Test]
    public Task Goods_dont_go_into_an_items_place_no_longer_in_use() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var locations = UseCase<ILocationEditor>(buyer);
        await locations.SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var chiller = (await locations.GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller");
        var yeast = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Yeast", null, null, w.Sack, null, null, null, null, null, null, null, null, chiller.Id, "C1", null, true, null, null, []), null), Cancellation);
        await locations.SaveAsync(new([], [chiller with { IsActive = false }], []), Cancellation);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, yeast, w.Sack, 4m, 50m)]), null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);

        await form.AutoFillCommand.ExecuteAsync();

        var row = form.ReceiveLines.Single();
        (row.Location!.Id, row.Sublocation).Should().Be((Location.WarehouseId, string.Empty), "the business's default place, with no shelf of the other's");
    });

    [Test]
    public Task A_row_whose_order_line_is_taken_away_goes_with_it_when_the_order_is_saved() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();

        form.SelectedLine = form.Lines[1];
        await form.RemoveLineCommand.ExecuteAsync();

        form.OrderLineOf(form.ReceiveLines[1]).Should().BeNull("its order line is gone");
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines.Select(l => l.OrderLineId).Should().Equal(form.Lines.Single().LineId);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m, "only the line left came in");
    });

    [Test]
    public Task A_line_dragged_to_another_place_is_one_undo_step_and_saved_in_its_new_place() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);

        // As the table's drag moves it (LineGrid.MoveLine): one step in the form's undo history.
        ((IUndoRecorder)form).AsUndoStep(() => form.Lines.Move(1, 0));
        form.Lines.Select(l => l.Quantity).Should().Equal(2m, 4m);
        form.HasUnsavedChanges.Should().BeTrue();
        await form.UndoCommand.ExecuteAsync();
        form.Lines.Select(l => l.Quantity).Should().Equal(4m, 2m);
        form.HasUnsavedChanges.Should().BeFalse();
        await form.RedoCommand.ExecuteAsync();

        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var saved = await UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(form.EditingId, Cancellation);
        saved.Lines.Select(l => l.Quantity).Should().Equal(2m, 4m);
    });

    [Test]
    public Task A_line_inserted_between_two_is_saved_there_and_one_left_blank_is_refused_by_its_place_in_the_table() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        var recorder = (IUndoRecorder)form;

        // As the table's Insert Line puts it in (LineGrid.InsertLineAsync): above the line picked, one undo step.
        recorder.AsUndoStep(() => form.Lines.Insert(1, form.NewLine()));
        form.HasUnsavedChanges.Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be("Line 2: select the item.", "the blank line is the table's second row, not left out with the line under it numbered 2");
        await form.UndoCommand.ExecuteAsync();
        (form.Lines.Count, form.HasUnsavedChanges).Should().Be((2, false));

        // One typed into between the two, and one left blank at the bottom, which Save leaves out.
        var between = form.NewLine();
        recorder.AsUndoStep(() => form.Lines.Insert(1, between));
        between.Item = form.Choices.Items.Single();
        between.Quantity = 3m;
        recorder.AsUndoStep(() => form.Lines.Add(form.NewLine()));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var saved = await UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(form.EditingId, Cancellation);
        saved.Lines.Select(l => l.Quantity).Should().Equal(4m, 3m, 2m);
        (form.Lines.Count, form.HasUnsavedChanges).Should().Be((3, false));
    });

    [Test]
    public Task A_row_inserted_blank_between_two_on_the_Receive_tab_is_refused_by_its_place_and_blank_rows_at_the_bottom_are_no_change() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        var recorder = (IUndoRecorder)form;
        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLines.Should().HaveCount(2);

        // As the tab's Insert Line puts it in: above the row picked, one undo step.
        recorder.AsUndoStep(() => form.ReceiveLines.Insert(1, form.NewReceiveLine()));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be("Line 2: select the line of PO-2026-0001 it brings in.", "the blank row is the table's second, not left out");
        await form.UndoCommand.ExecuteAsync();
        form.ReceiveLines.Should().HaveCount(2);

        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();

        // Insert Line with no row picked, on the Receive tab and on the Purchase tab, left as it is: Save would leave both out.
        recorder.AsUndoStep(() => form.ReceiveLines.Add(form.NewReceiveLine()));
        recorder.AsUndoStep(() => form.Lines.Add(form.NewLine()));
        form.HasUnsavedChanges.Should().BeFalse("blank rows at the bottom are no change to save");
        await form.UndoCommand.ExecuteAsync();
        await form.UndoCommand.ExecuteAsync();
        (form.ReceiveLines.Count, form.Lines.Count).Should().Be((2, 2), "Undo takes them back all the same");
    });

    [Test]
    public Task A_sack_kept_in_grams_starts_at_the_very_price_it_was_last_ordered_at() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        var sugar = await UseCase<IItemEditor>(buyer).SaveAsync(
            new ItemSaveRequest(flour with { Id = 0, Name = "Sugar", PurchasingFactor = 25000m, Suppliers = [] }, null), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, sugar, w.Sack, 4m, 1251m)]), null), Cancellation);

        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var line = view.Form!.NewLine();
        line.Item = view.Form.Choices.Items.Single(i => i.Id == sugar);

        line.UnitPrice.Should().Be(1251m);
    });

    [Test]
    public Task A_suppliers_price_of_0_is_none_and_the_line_starts_as_last_ordered() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m)]), null), Cancellation);
        await using (var db = CreateDbContext())
        {
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.LastPrice, 0m), Cancellation);
        }

        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Supplier = form.Choices.Suppliers.Single(c => c.Id == w.Mills);
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single(i => i.Id == w.Flour);

        line.UnitPrice.Should().Be(1300m);
    });

    [Test]
    public Task The_lists_filters_leave_the_orders_still_to_come_or_the_last_30_days_and_an_open_tab_leaves_them_on() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var today = DateOnly.FromDateTime(Clock.Now);
        async Task<int> OrderAsync(DateOnly day) => await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, day, w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);
        var (open, cancelled) = (await OrderAsync(today), await OrderAsync(today.AddDays(1 - PurchaseOrdersState.RecentDays)));
        var old = await OrderAsync(today.AddDays(-PurchaseOrdersState.RecentDays));
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(cancelled, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(cancelled, saved.UpdatedAt, "Not needed"), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        int[] Shown() => [.. view.List.Rows.Select(r => r.Entry.Id)];

        view.List.Filter = view.Unreceived;
        Shown().Should().Equal(open, old);
        view.List.Filter = view.Recent;
        Shown().Should().Equal(open, cancelled);

        view.OpenRecord(old);
        view.List.Filter.Should().BeNull("the list has to show the one looked for");
        view.List.Filter = view.Recent;
        view.OpenRecord(old);
        view.List.Filter.Should().Be(view.Recent, "its tab is open already");
    });

    [Test]
    public Task Reorder_stock_names_the_items_with_no_price_and_makes_no_order_until_theyre_unticked() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        foreach (var name in (string[])["Yeast", "Salt"])
        {
            await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(flour with { Id = 0, Name = name, Suppliers = [] }, null), Cancellation);
        }

        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.Reorder.LoadCommand.ExecuteAsync();
        await view.Reorder.MakeCommand.ExecuteAsync();

        view.Reorder.ErrorMessage.Should().Be("No price is known for: Salt, Yeast. Clear what has none, and order it on a new purchase order, where you can type its price.");
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Should().BeEmpty("Flour's is not made either");

        foreach (var row in view.Reorder.Rows.Where(r => r.Line.UnitPrice is null))
        {
            row.IsPicked = false;
        }

        await view.Reorder.MakeCommand.ExecuteAsync();
        view.Reorder.ErrorMessage.Should().BeNull();
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Should().ContainSingle();
    });

    [Test]
    public Task Reorder_stock_read_again_keeps_what_was_unticked_and_typed_though_the_items_figures_changed() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        var yeast = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(flour with { Id = 0, Name = "Yeast", Suppliers = [] }, null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.Reorder.LoadCommand.ExecuteAsync();
        ReorderRow Row(int item) => view.Reorder.Rows.Single(r => r.Line.ItemId == item);
        Row(w.Flour).Quantity = 9m;
        Row(yeast).IsPicked = false;
        var (typedIn, suggested) = (Row(w.Flour), Row(yeast).Line.Suggested);

        foreach (var item in (int[])[w.Flour, yeast])
        {
            var saved = await UseCase<IItemQueries>(buyer).GetAsync(item, Cancellation);
            await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(saved with { ReorderPoint = saved.ReorderPoint + 1000m, ReorderQuantity = 5000m }, null), Cancellation);
        }

        await view.Reorder.LoadCommand.ExecuteAsync();

        Row(w.Flour).Should().Match<ReorderRow>(r => r.IsPicked && r.Quantity == 9m && r.Line.Suggested != suggested);
        Row(yeast).Should().Match<ReorderRow>(r => !r.IsPicked && r.Quantity == r.Line.Suggested && r.Line.Suggested != suggested);
        Row(w.Flour).Should().BeSameAs(typedIn, "the table goes by the row: with another in its place, the box typed in would be gone");
    });

    [Test]
    public Task Reorder_stock_makes_an_open_order_that_opens_and_its_Receive_tab_brings_part_in_and_a_return_counts_on_its_line() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var view = await ViewAsync(buyer, w.BuyerUser);

        await view.Reorder.LoadCommand.ExecuteAsync();
        view.Reorder.Rows.Single().Should().Match<ReorderRow>(r => r.IsPicked && r.Quantity == 4m);
        await view.Reorder.MakeCommand.ExecuteAsync();
        view.Reorder.ErrorMessage.Should().BeNull();
        await view.Form!.WhenIdleAsync();
        await Settle.UntilAsync(view.Form, () => view.Form.AreDetailsReady && view.Form.EditingId != 0);
        var id = view.Form.EditingId;
        view.Form.Lines.Single().Quantity.Should().Be(4m);
        view.Reorder.SuccessMessage.Should().Be("1 purchase order created.");

        var form = view.Form;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Status == PurchaseOrderStatus.Placed);
        (form.ShowsReceiveTab, form.CanReceive, form.ReceiveNotYetText, form.ReceivedOfOrderText).Should().Be((true, true, (string?)null, "Received 0% of the order"));
        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLines.Single().Should().Match<ReceivedLineRow>(l =>
            l.Quantity == 4m && l.Unit!.Abbreviation == "sk" && l.OrderLineId == form.Lines.Single().LineId && l.Location!.Id == Location.WarehouseId);
        await form.UndoCommand.ExecuteAsync();
        form.ReceiveLines.Should().BeEmpty("Auto Fill is a step in the form's undo");
        await form.RedoCommand.ExecuteAsync();
        form.ReceiveLines.Single().Quantity = 3m;

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be($"PO-{DateTime.Today.Year}-0001 receipts saved.");
        (form.HasUnsavedChanges, form.Status, form.ReceivedOfOrderText, form.ReceiveLines.Single().Quantity)
            .Should().Be((false, PurchaseOrderStatus.PartlyReceived, "Received 75% of the order", (decimal?)3m));
        form.ReceivedTextOf(form.Lines.Single()).Should().Be("3 of 4");
        (form.ReceivedOf(form.Lines.Single()), form.ReceivedOf(new PurchaseOrderLineRow())).Should().Be((3m, (decimal?)null), "its column is sorted by the figure");
        form.OrderLineOf(form.ReceiveLines.Single())!.Text.Should().Be("Flour", "with no number of its line on the order");
        var adminUser = await SeedUserAsync("admin", isAdministrator: true);
        using (var admin = UseCasesAs(adminUser))
        using (var adminView = await ViewAsync(admin, Signed(adminUser)))
        {
            adminView.OpenRecord(form.EditingId);
            await Settle.UntilAsync(adminView.Form!, () => adminView.Form!.AreDetailsReady && adminView.Form.ReceiveLines.Count > 0);
            adminView.Form!.DeleteCommand.CanExecute().Should().BeFalse("goods have come in on it, so even an administrator keeps it");
        }

        // A return to the supplier (docs/adr/0050) counts on the order's line.
        var day = new DateOnly(2026, 12, 9);
        await UseCase<IStockReturnEditor>(buyer).ReturnAsync(new StockReturnSaveRequest(new StockReturnDetail(
            0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, day, w.Mills, null, null, null, 0, null, null,
            [new StockReturnLineDetail(0, form.ReceiveLines.Single().Id, null, 25m, Location.WarehouseId, string.Empty, day, "Wet sacks")]), null), Cancellation);

        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Rows.Count == 1);
        (view.List.Rows.Single().Entry.Status, view.List.Rows.Single().Entry.StatusNote).Should().Be(("Partly received", "75% received"));
        // Opened again, as another PC would after the return: the live change that reads it again is the window's.
        using var reopened = await ViewAsync(buyer, w.BuyerUser);
        reopened.OpenRecord(id);
        form = reopened.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.ReceiveLines.Count > 0);
        form.ReceivedTextOf(form.Lines.Single()).Should().Be("3 of 4, 1 back");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m);

        form.ReceiveLines.Single().Quantity = 5m;
        string? asked = null;
        using (form.ConfirmDelete.RegisterHandler(q =>
        {
            asked ??= q.Input;
            q.SetOutput(true);
        }))
        {
            await form.SaveCommand.ExecuteAsync();
        }

        asked.Should().StartWith("More than was ordered: 1 sk of Flour (line 1).");
        form.ErrorMessage.Should().BeNull();
        (form.Status, form.StatusText, form.ReceivedTextOf(form.Lines.Single()))
            .Should().Be((PurchaseOrderStatus.PartlyReceived, "All received", "5 of 4, 1 back"), "it stays open until it is completed");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m, "two more sacks came in on the same row");
    });

    [Test]
    public Task A_line_in_a_standard_unit_changed_since_still_says_what_came_in_its_own_unit() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var kg = (await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "gram", "g")], [], []), Cancellation);
        var gram = (await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "g").Id;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(buyer), w.Mills, new DateOnly(2026, 12, 9), Came(w.Flour, kg, 12.5m, Location.WarehouseId, string.Empty, null));
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(buyer).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = gram, PurchasingFactor = 25_000m, ReorderPoint = 50_000m, ReorderQuantity = 100_000m }, flour.UpdatedAt, new UnitConversionAnswer(kg, 1000m)),
            Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);

        view.OpenRecord((await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Lines.Count > 0);

        form.ReceivedTextOf(form.Lines.Single()).Should().Be("12.5 of 12.5", "a kilogram is none of the item's units now, but the line was saved at 1,000 g");
    });

    [Test]
    public Task An_open_order_s_line_in_the_old_standard_unit_keeps_it_and_Auto_Fill_receives_it_in_the_new() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var kg = (await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "gram", "g")], [], []), Cancellation);
        var gram = (await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "g").Id;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, w.Flour, kg, 12.5m, 52m)]), null), Cancellation);
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(buyer).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = gram, PurchasingFactor = 25_000m, ReorderPoint = 50_000m, ReorderQuantity = 100_000m }, flour.UpdatedAt, new UnitConversionAnswer(kg, 1000m)),
            Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);

        await form.AutoFillCommand.ExecuteAsync();

        var line = form.Lines.Single();
        (line.Unit!.Abbreviation, line.Quantity, line.UnitPrice).Should().Be(("kg", (decimal?)12.5m, (decimal?)52m), "the order went to the supplier as it is");
        form.UnitsFor(line).Select(u => u.Abbreviation).Should().Contain("kg", "its own unit, kept, though Flour no longer has it");
        form.ReceiveLines.Single().Should().Match<ReceivedLineRow>(r => r.Unit!.Abbreviation == "g" && r.Quantity == 12_500m, "what comes is counted in the standard unit");
        line.Unit = form.UnitsFor(line).Single(u => u.Abbreviation == "g");
        line.UnitPrice.Should().Be(0.052m, "its price per kg, per g");
    });

    [Test]
    public Task Auto_Fill_receives_what_s_left_of_a_line_in_the_old_standard_unit_as_it_s_kept_not_rounded_in_the_old() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var kg = (await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "gram", "g")], [], []), Cancellation);
        var gram = (await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "g").Id;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, w.Flour, kg, 1m, 52m)]), null), Cancellation);
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(buyer).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = gram, PurchasingFactor = 25_000m, ReorderPoint = 50_000m, ReorderQuantity = 100_000m }, flour.UpdatedAt, new UnitConversionAnswer(kg, 1000m)),
            Cancellation);
        var order = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(
            id,
            [Came(w.Flour, gram, 666.75m) with { PurchaseOrderLineId = order.Lines.Single().Id, ReceivedOn = new DateOnly(2026, 12, 9) }],
            order.UpdatedAt), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);

        await form.AutoFillCommand.ExecuteAsync();

        form.ReceiveLines[1].Should().Match<ReceivedLineRow>(r => r.Unit!.Abbreviation == "g" && r.Quantity == 333.25m, "not 0.3333 kg, 333.3 g, more than is left");
    });

    [Test]
    public Task A_column_turned_off_sends_what_its_row_starts_with_not_what_was_typed_before_it_went() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await AsksForSublocationAsync(w);
        var typed = await OpenTwoLinesAsync(w);
        await typed.AutoFillCommand.ExecuteAsync();
        typed.ReceiveLines[0].Sublocation = "B2";
        await typed.SaveCommand.ExecuteAsync();
        typed.ErrorMessage.Should().BeNull();
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(new ReceivingFields(Sublocation: false), AllowsNegativeStock: false), Cancellation);

        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(typed.EditingId);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);
        form.ReceiveLines[0].Should().Match<ReceivedLineRow>(l => l.Sublocation == "B2",
            "a row already in stock keeps what it came in under, the column gone or not");
        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLines[^1].Sublocation = "C7";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines[0].Sublocation.Should().Be("B2", "Save leaves what came in on a shelf there, the column gone");
        form.ReceiveLines[^1].Should().Match<ReceivedLineRow>(l => l.Sublocation.Length == 0,
            "the item's own place, though a shelf was typed while the column showed");
    });

    [Test]
    public Task A_lines_item_list_tells_whats_on_hand_and_on_order_and_adds_an_item_onto_the_line() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Supplier = form.Choices.Suppliers.Single();
        var flour = form.Choices.Items.Single();
        form.FiguresOf(flour).Should().Be(new ItemFigures(w.Flour, null, 0m, 100m, 50m), "4 sacks of 25 kg are to come");
        (form.StandardUnitOf(flour), form.OrderUnitOf(flour)?.Abbreviation, form.LastPriceOf(flour)).Should().Be(("kg", "sk", (decimal?)1250m));

        NewOrderItem? answer = null;
        List<string> asked = [];
        using var _ = form.PromptForNewItem.RegisterHandler(question =>
        {
            asked.Add(question.Input);
            question.SetOutput(answer);
        });
        var line = form.NewLine();
        form.Lines.Add(line);
        await form.AddItemAsync(line, "Yeast");
        line.Item.Should().BeNull("it was thought better of");

        var kilogram = form.Choices.Units.Single(u => u.Abbreviation == "kg").Id;
        answer = new NewOrderItem(" Yeast ", kilogram);
        await form.AddItemAsync(line, "Yeast");
        form.ErrorMessage.Should().BeNull();
        asked.Should().Equal("Yeast", "Yeast");
        (line.Item?.Name, line.Unit?.Abbreviation).Should().Be(("Yeast", "kg"));
        form.Choices.Items.Should().HaveCount(2);

        // A name that's listed after all, in any case, is picked rather than added.
        answer = new NewOrderItem("flour", kilogram);
        await form.AddItemAsync(line, "flour");
        line.Item?.Id.Should().Be(w.Flour);
        form.Choices.Items.Should().HaveCount(2);

        form.TryUndo().Should().BeTrue();
        form.Lines.Single().Item?.Name.Should().Be("Yeast", "each is an undo step");
    });

    [Test]
    public Task An_item_added_onto_a_filled_line_takes_no_price_and_finds_a_line_read_again_meanwhile() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        var row = form.Lines[1];
        using var _ = form.PromptForNewItem.RegisterHandler(async question =>
        {
            // The order saved on another PC while this one asks.
            var stored = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(form.EditingId, Cancellation);
            await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(stored with { Remarks = "Rush" }, stored.UpdatedAt), Cancellation);
            await form.LoadCommand.ExecuteAsync();
            question.SetOutput(new NewOrderItem("Yeast", form.Choices.Units.Single(u => u.Abbreviation == "kg").Id));
        });

        await form.AddItemAsync(row, "Yeast");

        form.ErrorMessage.Should().BeNull();
        form.Lines.Should().NotContain(row, "the order was read again");
        form.Lines.Select(l => (l.Item?.Name, l.UnitPrice)).Should().Equal([("Flour", (decimal?)1250m), ("Yeast", null)], "flour's price is not yeast's");
    });

    [Test]
    public Task Someone_who_cant_edit_items_adds_none_from_an_order() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        var clerkUser = await SeedUserAsync("clerk", rights: [Right(AccessArea.PurchaseOrders, edit: true)]);
        using var clerk = UseCasesAs(clerkUser);
        using var view = await ViewAsync(clerk, Signed(clerkUser));
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        using var _ = form.PromptForNewItem.RegisterHandler(question => throw new InvalidOperationException("It is not asked."));

        (form.CanEditOrder, form.CanAddItem, form.CanViewItems).Should().Be((true, false, false));
        await form.AddItemAsync(form.NewLine(), "Yeast");

        form.Choices.Items.Should().ContainSingle();
        w.Buyer.Dispose();
    });

    [Test]
    public Task The_list_is_a_table_the_newest_first_put_in_a_columns_order_by_its_header_and_searched_by_what_it_shows_or_the_supplier() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var sweet = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Sweet Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        async Task<int> OrderAsync(int day, int supplier) => await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, day), supplier, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);

        // Numbered 1, 2, 3; dated the 8th, the 5th and the 7th; the first cancelled.
        var (first, second, third) = (await OrderAsync(8, w.Mills), await OrderAsync(5, sweet), await OrderAsync(7, w.Mills));
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(first, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(first, saved.UpdatedAt, "Not needed"), Cancellation);

        var viewState = new InMemoryViewStateStore();
        using var view = await ViewAsync(buyer, w.BuyerUser, viewState);
        var list = view.List;
        int[] Shown() => [.. list.Rows.Select(r => r.Entry.Id)];

        (list.SortedBy, list.IsReversed).Should().Be((FormsColumn.Date, true));
        Shown().Should().Equal([first, third, second], "the newest first");
        var row = list.Find(first)!;
        (row.Title, row.Entry.Status, row.DateText).Should().Be(("PO-2026-0001", "Cancelled", new DateOnly(2026, 12, 8).ToString("MMM d, yyyy", CultureInfo.CurrentCulture)));

        await list.SortByCommand.ExecuteAsync(FormsColumn.Number);
        Shown().Should().Equal(first, second, third);
        await list.SortByCommand.ExecuteAsync(FormsColumn.Number);
        Shown().Should().Equal([third, second, first], "a second click turns it about");
        await list.SortByCommand.ExecuteAsync(FormsColumn.Status);
        Shown().Should().Equal([third, second, first], "what is open first, the newest first within it");
        await list.SortByCommand.ExecuteAsync(FormsColumn.Status);
        Shown().Should().Equal([first, third, second], "only the status is turned about");

        using (var again = await ViewAsync(buyer, w.BuyerUser, viewState))
        {
            (again.List.SortedBy, again.List.IsReversed).Should().Be((FormsColumn.Status, true), "the order is kept for next time");
        }

        foreach (var (text, found) in new[] { ("sweet", second), ("cancel", first), ("0003", third) })
        {
            list.SearchText = text;
            Shown().Should().Equal([found], text);
        }

        // One the search hides, opened from elsewhere: the search gives way, and its row is picked.
        view.OpenRecord(first);
        list.SearchText.Should().BeEmpty();
        list.SelectedTreeNode.Should().Be(list.Find(first));

        await list.NewFormCommand.ExecuteAsync();
        (list.Rows[0].IsNew, list.Rows[0].Title, list.Rows[0].Entry.Status, list.Rows[0].DateText).Should().Be((true, "New order", "Not saved yet", ""));
        list.SelectedTreeNode.Should().Be(list.Rows[0]);
        await list.SortByCommand.ExecuteAsync(FormsColumn.Number);
        Shown().Should().Equal([0, first, second, third], "a new order's row stays first");

        // A click opens the order in its form.
        list.SelectedTreeNode = list.Find(second);
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == second);

        // As in the window's tabs: with changes in it, a click and New ask first. On Cancel it stays, and the row picked goes back to it.
        var form = view.Form!;
        view.OpensInPlace = true;
        var (answer, asked) = (UnsavedChangesAnswer.Cancel, 0);
        using var answers = view.ConfirmUnsavedChanges.RegisterHandler(question =>
        {
            asked++;
            question.SetOutput(answer);
        });
        form.Remarks = "Call first";
        list.SelectedTreeNode = list.Find(third);
        await Settle.UntilAsync(form, () => asked == 1 && list.SelectedTreeNode == list.Find(second));
        await list.NewFormCommand.ExecuteAsync();
        (view.Form, form.EditingId, form.Remarks, asked).Should().Be((form, second, "Call first", 2));
        Shown().Should().Equal([first, second, third], "no new order's row");

        // Thrown away, the one picked takes the same form, and one kept has a tab of its own, unless there's no room.
        answer = UnsavedChangesAnswer.DontSave;
        list.SelectedTreeNode = list.Find(third);
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.EditingId == third);
        (view.Tabs.All.Count, form.HasUnsavedChanges).Should().Be((1, false));
        view.MayAddTab = () => false;
        (await view.OpenMadeAsync([first])).Should().BeFalse();
        view.MayAddTab = null;
        (await view.OpenMadeAsync([first])).Should().BeTrue();
        view.Tabs.All.Select(tab => tab.RecordId).Should().Equal(third, first);
    });

    [Test]
    public Task Copy_asks_about_changes_first_and_leaves_out_ones_thrown_away() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, "As saved", null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpensInPlace = true;
        var answer = UnsavedChangesAnswer.DontSave;
        using var answers = view.ConfirmUnsavedChanges.RegisterHandler(question => question.SetOutput(answer));
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.EditingId == id);

        form.Remarks = "Discarded";
        form.Lines[0].Quantity = 9m;
        await form.CopyCommand.ExecuteAsync();
        (view.Form!.EditingId, view.Form.Remarks, view.Form.Lines.Select(l => l.Quantity).First()).Should().Be((0, "As saved", (decimal?)4m));

        view.OpenRecord(id);
        await Settle.UntilAsync(form, () => view.Form is { AreDetailsReady: true } opened && opened.EditingId == id);
        (form, answer) = (view.Form!, UnsavedChangesAnswer.Save);
        form.Remarks = "Saved on the way";
        await form.CopyCommand.ExecuteAsync();
        (view.Form!.EditingId, view.Form.Remarks).Should().Be((0, "Saved on the way"));
    });

    [Test]
    public Task The_list_says_All_received_only_once_every_line_has_come_whatever_the_percentage_rounds_to() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 1000m, 1250m)]), null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);
        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLines.Single().Quantity = 999m;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        await view.LoadCommand.ExecuteAsync();

        (view.List.Rows.Single().Entry.Status, view.List.Rows.Single().Entry.StatusNote).Should().Be(("Partly received", "100% received"));
    });

    // An open order of 4 and 2 sacks of flour, its form opened and ready to receive; the view stays open with it.
    private static async Task<PurchaseOrderForm> OpenTwoLinesAsync(World w)
    {
        var id = await UseCase<IPurchaseOrderEditor>(w.Buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)]), null), Cancellation);
        var view = await ViewAsync(w.Buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);
        return form;
    }

    private static async Task<PurchaseOrdersState> ViewAsync(ServiceProvider services, SignedInUser user, InMemoryViewStateStore? viewState = null)
    {
        var current = new CurrentUserState();
        current.Set(user);
        var view = new PurchaseOrdersState(
            UseCase<IPurchaseOrderQueries>(services),
            new PurchaseOrderEditors(UseCase<IPurchaseOrderEditor>(services), UseCase<IPurchaseOrderStockEditor>(services), UseCase<IItemEditor>(services)), current, viewState ?? new InMemoryViewStateStore(), Clock, Logger);
        view.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private sealed record World(ServiceProvider Buyer, SignedInUser BuyerUser, int Flour, int Sack = 0, int Mills = 0);

    // Flour purchased in sacks from Mills Co, kept at the warehouse.
    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.StockControl, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        // The real clock: on a fixed one, a save on one PC stamps the time the other's form took, and nothing shows as saved since.
        var buyer = UseCasesAs(buyerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, Location.WarehouseId, string.Empty, null, true, null, null, []), null), Cancellation);
        await SeedSupplierPriceAsync(flour, mills, 1250m);
        return new World(buyer, Signed(buyerUser), flour, sack, mills);
    }

    // The Receive tab's Sublocation column turned on, off as a new business starts: before a form opens, which reads it then.
    private static async Task AsksForSublocationAsync(World w) =>
        await UseCase<IStoresSettingsEditor>(w.Buyer).SaveAsync(new StoresSettingsDetail(new ReceivingFields(Sublocation: true), AllowsNegativeStock: false), Cancellation);

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit))]);
}
