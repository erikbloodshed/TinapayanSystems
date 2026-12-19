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
using TinapayanMMS.UseCases.StockControl;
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
        (form.ShowsReceiveTab, form.ReceiveNotYetText).Should().Be((false, "Goods come in here once the order is saved."));
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("PO-2026-0001 is saved: goods can come against it.");
        (form.Number, form.Status, form.StatusText, form.CanEditOrder).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Placed, "Open", true));
        (form.ShowsReceiveTab, form.CanReceive, form.ReceiveNotYetText).Should().Be((true, true, (string?)null));
        buyerView.List.Tree.Folder(PurchaseOrdersState.OpenFolder).Children.Should().ContainSingle();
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

        asked.Should().Be("Delete PO-2026-0001? It goes for good, with any lines typed on its Receive tab, and its number isn't used again. This can't be undone.");
        adminView.List.VisibleEntries.Should().BeEmpty("the order is gone, and its folder with it");
        adminView.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task A_supplier_on_VAT_puts_the_order_on_it_its_line_is_discounted_and_saved_and_Copy_starts_a_new_draft_like_it() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var mills = (await UseCase<ISupplierEditor>(buyer).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);

        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Location!.Id.Should().Be(Location.WarehouseId, "a new order is received into the shop's default place");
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
            "an item picked again starts at its own unit and price, and the amount off the last one doesn't carry over");
        line.Unit = form.Choices.Units.Single(u => u.Abbreviation == "sk");
        line.Discount = 10m;
        line.IsDiscountPercent = true;
        form.Totals.Should().Be(new OrderTotals(5000m, 500m, 540m, 5040m));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(form.EditingId, Cancellation);
        (saved.TaxingSchemeId, saved.TaxName, saved.TaxRate, saved.LocationId, saved.Lines.Single().Discount)
            .Should().Be(((int?)TaxingScheme.VatId, "VAT", 12m, (int?)Location.WarehouseId, 10m));

        await form.CopyCommand.ExecuteAsync();
        var copy = view.Form!;
        (copy.EditingId, copy.HasUnsavedChanges, copy.Supplier?.Name).Should().Be((0, true, "Mills Co"));
        copy.Lines.Single().Should().Match<PurchaseOrderLineRow>(l => l.LineId == 0 && l.Quantity == 4m && l.Discount == 10m && l.IsDiscountPercent);
        (copy.TaxingScheme?.Id, copy.Total).Should().Be(((int?)TaxingScheme.VatId, 5040m), "the copy keeps the order's taxing scheme");

        copy.TaxingScheme = copy.Choices.TaxingSchemes.Single(t => t.Id == TaxingScheme.NoTaxId);
        (copy.TaxText, copy.Total).Should().Be(("Tax 0%", 4500m), "another scheme picked taxes the lines at its rate");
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
            "a new row starts on the day of the row above, as it is when it's typed into");

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("What came in on PO-2026-0001 and what went back are saved.");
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
        var scheme = form.TaxingScheme?.Id;
        form.Supplier = form.Choices.Suppliers.Single(c => c.Name == "Bakers Supply");
        (form.TaxingScheme?.Id).Should().Be(scheme, "correcting the supplier once goods came leaves the order's tax as it is, though Bakers Supply charges none");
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
        halfTyped.LotNumber = "L9";

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("Line 3: pick the line of PO-2026-0001 it brings in.");
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(form.EditingId, Cancellation)).Received.Should().BeEmpty("the save was refused whole");
        form.ReceiveLines.Should().HaveCount(3, "what's typed stays as it is");

        form.SelectedReceiveLine = halfTyped;
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.StatusText).Should().Be((PurchaseOrderStatus.PartlyReceived, "All received"));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(150m);
    });

    [Test]
    public Task A_return_rows_goods_go_back_as_its_save_settles_them_and_a_new_row_takes_the_row_aboves_reason() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        form.SelectedReceiveLine = form.ReceiveLines[1];
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        await form.ReturnAutoFillCommand.ExecuteAsync();
        var wet = form.ReturnLines.Single();
        (wet.Quantity, wet.Reason) = (10m, "Wet sacks");
        var drawnBefore = form.NewReturnLine();
        (drawnBefore.Reason, drawnBefore.ReturnedOn).Should().Be((string.Empty, (DateOnly?)null), "an empty row shows no day or reason");
        drawnBefore.Quantity = 1m;
        (drawnBefore.Reason, drawnBefore.ReturnedOn).Should().Be(("Wet sacks", (DateOnly?)new DateOnly(2026, 12, 9)),
            "a new row starts as the row above is when it's typed into");

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.ReturnLines[0].Should().Match<PurchaseOrderReturnRow>(l => l.Quantity == 10m && l.Reason == "Wet sacks" && l.Id != 0);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(90m, "100 kg came in and 10 kg went back");
    });

    [Test]
    public Task Auto_Fill_sends_back_the_stock_of_a_lot_two_rows_share_once_over() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);

        // Two deliveries of one supplier lot, into the same place: one and the same stock, 150 kg of it.
        await form.AutoFillCommand.ExecuteAsync();
        foreach (var row in form.ReceiveLines.Where(l => l.Item is not null))
        {
            row.LotNumber = "L1";
        }

        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();

        // 30 kg of the lot go back first, so what's left there (120) is less than what the two rows brought (100 + 50).
        await form.ReturnAutoFillCommand.ExecuteAsync();
        form.ReturnLines[0].Quantity = 30m;
        form.ReturnLines[0].Reason = "Wet sacks";
        form.SelectedReturnLine = form.ReturnLines[1];
        await form.RemoveReturnLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();

        await form.ReturnAutoFillCommand.ExecuteAsync();

        form.ReturnLines.Where(l => l is { IsBlank: false, Id: 0 }).Sum(l => l.Quantity ?? 0m).Should().Be(120m,
            "what's left of the lot there goes back once: a row of either delivery takes from the one stock it has, "
            + "and the 30 already gone are out of it, not taken off twice");
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull("every row sends back stock that's there");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
    });

    [Test]
    public Task With_Expiry_off_a_shelf_life_changed_since_leaves_a_saved_rows_goods_in_the_lot_they_came_into() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync(expires: true, shelfLifeDays: 30);
        using var buyer = w.Buyer;
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(30, ReceivingFields.All with { Expiry = false }, AllowsNegativeStock: false), Cancellation);
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        form.SelectedReceiveLine = form.ReceiveLines[1];
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var came = form.ReceiveLines[0].ExpiryDate;

        // The shelf life is changed on Items, and the tab is saved again for something else: what's in stock stays where
        // it is, in the lot it came into, rather than moving to a lot of the new expiry behind the user's back.
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Items.Where(i => i.Id == w.Flour).ExecuteUpdateAsync(i => i.SetProperty(x => x.ShelfLifeDays, 90), Cancellation);
        }

        await form.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Choices.Items.Single().ShelfLifeDays == 90);
        form.ReceiveLines[0].Reference = "DR-77";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines[0].Should().Match<ReceivedLineRow>(l => l.ExpiryDate == came && l.Reference == "DR-77");
        var lots = await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation);
        (lots.Total, lots.Lots.Count).Should().Be((100m, 1), "the goods stayed in the one lot they came into");
    });

    [Test]
    public Task Auto_Fill_counts_what_a_saved_return_row_raised_asks_for_over_what_it_sent() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        form.SelectedReceiveLine = form.ReceiveLines[1];
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        await form.ReturnAutoFillCommand.ExecuteAsync();
        form.ReturnLines[0].Quantity = 20m;
        form.ReturnLines[0].Reason = "Wet sacks";
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();

        // 100 kg came in, 20 went back, and 50 of what's left are wasted: the lot has 30 at its place, less than the 80
        // the row it came in on could still send back.
        var lot = (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Lots.Single();
        await UseCase<IStockAdjustmentEditor>(buyer).PostAsync(new StockAdjustmentSaveRequest(new StockAdjustmentDetail(
            0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, new DateOnly(2026, 12, 9), null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(w.Flour, lot.LotId, string.Empty, null, Location.WarehouseId, string.Empty, 0m, -50m, WastageReason.Spoiled)]), null), Cancellation);

        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(form.EditingId);
        var reopened = view.Form!;
        await Settle.UntilAsync(reopened, () => reopened.AreDetailsReady && reopened.ReturnLines.Count > 0);

        // The saved row is raised to 50 before Auto Fill: the 30 it now asks for over what it sent are all the lot has.
        reopened.ReturnLines[0].Quantity = 50m;
        await reopened.ReturnAutoFillCommand.ExecuteAsync();

        reopened.ReturnLines.Where(l => !l.IsBlank).Sum(l => l.Quantity ?? 0m).Should().Be(50m, "there's nothing left of the lot to fill a row with");
        await reopened.SaveCommand.ExecuteAsync();
        reopened.ErrorMessage.Should().BeNull("Auto Fill asks for no more than the lot has left");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
    });

    [Test]
    public Task With_Expiry_off_a_row_that_came_in_before_its_item_expired_takes_the_expiry_its_shelf_life_gives() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(30, ReceivingFields.All with { Expiry = false }, AllowsNegativeStock: false), Cancellation);
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        form.SelectedReceiveLine = form.ReceiveLines[1];
        await form.RemoveReceiveLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines[0].ExpiryDate.Should().BeNull("flour doesn't expire yet, so its goods came in with no expiry");

        // Flour is told on Items that it expires, 30 days from the day it came: the row saved before has no expiry to
        // keep, and takes the one its item's shelf life gives, rather than holding the tab's next save back.
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(flour with { TracksExpiry = true, ShelfLifeDays = 30 }, flour.UpdatedAt), Cancellation);
        await form.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Choices.Items.Single().TracksExpiry);
        form.ReceiveLines[0].Reference = "DR-9";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull("there's a shelf life to date it by");
        form.ReceiveLines[0].Should().Match<ReceivedLineRow>(l => l.ExpiryDate == new DateOnly(2027, 1, 8) && l.Reference == "DR-9");
    });

    [Test]
    public Task The_tabs_lights_go_red_yellow_green_as_the_order_goes_and_what_came_keeps_its_light_once_its_reopened() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var view = await ViewAsync(buyer, w.BuyerUser);
        await view.List.NewFormCommand.ExecuteAsync();
        (view.Form!.OrderLight, view.Form.ReceiveLight, view.Form.ReturnLight).Should().Be((TabLight.Red, TabLight.Red, TabLight.Red), "nothing's ordered yet");
        var form = await OpenTwoLinesAsync(w);
        (form.OrderLight, form.ReceiveLight, form.ReturnLight).Should().Be((TabLight.Green, TabLight.Red, TabLight.Red));

        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLight.Should().Be(TabLight.Yellow, "goods are coming in on it");
        await form.SaveCommand.ExecuteAsync();
        await form.ReturnAutoFillCommand.ExecuteAsync();
        form.ReturnLines[0].Reason = "Wet sacks";
        await form.SaveCommand.ExecuteAsync();
        (form.ReceiveLight, form.ReturnLight).Should().Be((TabLight.Yellow, TabLight.Green), "something has gone back");
        using (form.AskReason.RegisterHandler(q => q.SetOutput("Mill closed")))
        {
            await form.CompleteCommand.ExecuteAsync();
        }

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.ReceiveLight).Should().Be((PurchaseOrderStatus.Received, TabLight.Green), "everything came, and it's completed");
        using (form.ConfirmDelete.RegisterHandler(q => q.SetOutput(true)))
        {
            await form.ReopenCommand.ExecuteAsync();
        }

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.ReceiveLight, form.ReturnLight).Should().Be((PurchaseOrderStatus.PartlyReceived, TabLight.Yellow, TabLight.Green),
            "reopening leaves what came and what went back (docs/adr/0045)");
        form.SelectedLine = form.Lines[0];
        (form.ReceiveLines.Count, form.Lines.All(form.HasCome), form.RemoveLineCommand.CanExecute()).Should().Be((2, true, false),
            "what came keeps its lines: each is taken off the Receive tab first");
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

        asked.Should().Be("Receive everything still to come of PO-2026-0001 into stock today, as ordered, and complete it?");
        form.ErrorMessage.Should().BeNull();
        (form.Status, form.SuccessMessage).Should().Be((PurchaseOrderStatus.Received, "Everything on PO-2026-0001 came, and it's completed."));
        form.ReceiveLines.Select(l => (l.Quantity, l.ReceivedOn)).Should().Equal(
            [((decimal?)4m, (DateOnly?)new DateOnly(2026, 12, 9)), (2m, new DateOnly(2026, 12, 9))]);
        form.ReceiveEverythingCommand.CanExecute().Should().BeFalse("everything has come");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(150m);
    });

    [Test]
    public Task Receive_Everything_sends_an_item_that_expires_with_no_shelf_life_to_the_Receive_tab_for_its_expiry() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var cream = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Cream", null, null, w.Sack, null, null, null, null, null, null, w.Mills, null, Location.WarehouseId, string.Empty, true, null, null, true, null, null, []),
            null), Cancellation);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 9), w.Mills, null, null, null, 0, null, null,
            [new PurchaseOrderLineDetail(0, cream, w.Sack, 2m, 100m)]), null), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(id);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);
        string? asked = null;
        using (form.ConfirmDelete.RegisterHandler(q =>
        {
            asked = q.Input;
            q.SetOutput(true);
        }))
        {
            await form.ReceiveEverythingCommand.ExecuteAsync();
        }

        form.ErrorMessage.Should().Be("Cream expires, and has no shelf life to suggest when: receive it on the Receive tab, typing its lot's expiry.");
        (asked, form.ReceiveLines.Count, form.Status).Should().Be(((string?)null, 0, PurchaseOrderStatus.Placed), "nothing was asked or saved");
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
        form.ErrorMessage.Should().Be("Line 2: pick the item.", "the blank line is the table's second row, not left out with the line under it numbered 2");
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
        form.ErrorMessage.Should().Be("Line 2: pick the line of PO-2026-0001 it brings in.", "the blank row is the table's second, not left out");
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
    public Task Reorder_stock_makes_an_open_order_that_opens_and_its_Receive_tab_brings_part_in_and_its_Return_tab_sends_some_back() => UiThread.RunAsync(async () =>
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
        view.Reorder.SuccessMessage.Should().Be("1 purchase order made: goods can come against it.");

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
        form.SuccessMessage.Should().Be("What came in on PO-2026-0001 and what went back are saved.");
        (form.HasUnsavedChanges, form.Status, form.ReceivedOfOrderText, form.ReceiveLines.Single().Quantity)
            .Should().Be((false, PurchaseOrderStatus.PartlyReceived, "Received 75% of the order", (decimal?)3m));
        form.ReceivedTextOf(form.Lines.Single()).Should().Be("3 of 4");
        var adminUser = await SeedUserAsync("admin", isAdministrator: true);
        using (var admin = UseCasesAs(adminUser))
        using (var adminView = await ViewAsync(admin, Signed(adminUser)))
        {
            adminView.OpenRecord(form.EditingId);
            await Settle.UntilAsync(adminView.Form!, () => adminView.Form!.AreDetailsReady && adminView.Form.ReceiveLines.Count > 0);
            adminView.Form!.DeleteCommand.CanExecute().Should().BeFalse("goods have come in on it, so even an administrator keeps it");
        }

        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Tree.Folder(PurchaseOrdersState.OpenFolder).Children.Count == 1);
        ((FormLeafNode)view.List.Tree.Folder(PurchaseOrdersState.OpenFolder).Children.Single()).Entry.Caption.Should().EndWith("Mills Co · 75% received");
        form = view.Form;
        await Settle.UntilAsync(form, () => form.AreDetailsReady);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);

        await form.ReturnAutoFillCommand.ExecuteAsync();
        var back = form.ReturnLines.Single();
        form.ReturnLotOf(back)!.Text.Should().Be("1 · Flour · PO-2026-0001/1 · Warehouse (75 kg)");
        (back.Quantity, back.ReturnedOn).Should().Be(((decimal?)75m, (DateOnly?)new DateOnly(2026, 12, 9)), "Auto Fill sends back all of each lot that can go, today");
        back.Quantity = 25m;
        back.Reason = "Wet sacks";

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.ReturnLines.Single().Quantity, form.ReturnLines.Single().Reason)
            .Should().Be((PurchaseOrderStatus.PartlyReceived, (decimal?)25m, "Wet sacks"));
        form.ReceivedTextOf(form.Lines.Single()).Should().Be("3 of 4, 1 back");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m);

        // A Return row typed in half holds back the whole save, the Receive tab's rows with it.
        var halfTyped = form.NewReturnLine();
        form.ReturnLines.Add(halfTyped);
        halfTyped.Quantity = 5m;
        form.ReceiveLines.Single().Quantity = 5m;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be("Line 2: pick the lot that goes back.", "Save keeps both tabs as typed");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m, "nothing of the save went in");

        form.SelectedReturnLine = halfTyped;
        await form.RemoveReturnLineCommand.ExecuteAsync();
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
            .Should().Be((PurchaseOrderStatus.PartlyReceived, "All received", "5 of 4, 1 back"), "it stays open until it's completed");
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
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(buyer), w.Mills, new DateOnly(2026, 12, 9), Came(w.Flour, kg, 12.5m, "L1", null, Location.WarehouseId, string.Empty, null));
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
            [Came(w.Flour, gram, 666.75m, "L1") with { PurchaseOrderLineId = order.Lines.Single().Id, ReceivedOn = new DateOnly(2026, 12, 9) }],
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
        var w = await WorldAsync(expires: true, shelfLifeDays: 30);
        using var buyer = w.Buyer;
        var typed = await OpenTwoLinesAsync(w);
        await typed.AutoFillCommand.ExecuteAsync();
        var row = typed.ReceiveLines[0];
        (row.LotNumber, row.Temperature, row.Sublocation) = ("SUP-123", 4m, "B2");
        await typed.SaveCommand.ExecuteAsync();
        typed.ErrorMessage.Should().BeNull();
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(30, new ReceivingFields(false, false, false, false), AllowsNegativeStock: false), Cancellation);

        using var view = await ViewAsync(buyer, w.BuyerUser);
        view.OpenRecord(typed.EditingId);
        var form = view.Form!;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.CanReceive);
        form.ReceiveLines[0].Should().Match<ReceivedLineRow>(l => l.LotNumber == "SUP-123" && l.Temperature == 4m && l.Sublocation == "B2",
            "a row already in stock keeps what it came in under, the columns gone or not");
        await form.AutoFillCommand.ExecuteAsync();
        var later = form.ReceiveLines[^1];
        later.ReceivedOn = new DateOnly(2026, 12, 1);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines[^1].Should().Match<ReceivedLineRow>(l =>
            l.LotNumber == "PO-2026-0001/2" && l.Temperature == null && l.Sublocation.Length == 0 && l.ExpiryDate == new DateOnly(2026, 12, 31),
            "no typed lot, no temperature, the item's own place, and 30 days from the day it came, though it was first filled in from today");
    });

    [Test]
    public Task With_Expiry_off_an_item_that_expires_with_no_shelf_life_is_refused_saying_why_until_it_has_one() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync(expires: true);
        using var buyer = w.Buyer;
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(30, ReceivingFields.All with { Expiry = false }, AllowsNegativeStock: false), Cancellation);
        var form = await OpenTwoLinesAsync(w);
        await form.AutoFillCommand.ExecuteAsync();
        const string Why = "Flour expires, and has no shelf life to suggest when: give it one on Items, or turn on Expiry in Settings → Stock and Purchasing and type its lot's expiry.";

        await form.SaveCommand.ExecuteAsync();
        (form.ErrorMessage, form.HasUnsavedChanges).Should().Be((Why, true), "Save says why, and keeps what's typed");

        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Items.Where(i => i.Id == w.Flour).ExecuteUpdateAsync(i => i.SetProperty(x => x.ShelfLifeDays, 10), Cancellation);
        }

        await form.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Choices.Items.Single().ShelfLifeDays == 10);
        await form.AutoFillCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.ReceiveLines[0].ExpiryDate.Should().Be(new DateOnly(2026, 12, 19), "the shelf life given since, from the day it came");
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

    private static async Task<PurchaseOrdersState> ViewAsync(ServiceProvider services, SignedInUser user)
    {
        var current = new CurrentUserState();
        current.Set(user);
        var view = new PurchaseOrdersState(
            UseCase<IPurchaseOrderQueries>(services), UseCase<IPurchaseOrderEditor>(services), UseCase<IPurchaseOrderStockEditor>(services), current, Clock, Logger);
        view.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private sealed record World(ServiceProvider Buyer, SignedInUser BuyerUser, int Flour, int Sack = 0, int Mills = 0);

    // Flour bought in sacks from Mills Co, kept at the warehouse; it expires only when told so, after its shelf life if it has one.
    private async Task<World> WorldAsync(bool expires = false, int? shelfLifeDays = null)
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.StockControl, edit: true),
        ]);
        // The real clock: on a fixed one, a save on one PC stamps the time the other's form took, and nothing shows as saved since.
        var buyer = UseCasesAs(buyerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, Location.WarehouseId, string.Empty, expires, shelfLifeDays, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return new World(buyer, Signed(buyerUser), flour, sack, mills);
    }

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit))]);
}
