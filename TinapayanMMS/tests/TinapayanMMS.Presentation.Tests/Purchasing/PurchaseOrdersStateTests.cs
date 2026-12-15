using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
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
    public Task A_new_orders_line_starts_at_the_suppliers_last_price_and_the_manager_not_the_buyer_approves_it() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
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
        (form.ShowsReceiveTab, form.ReceiveTabText, form.ReceiveNotYetText).Should().Be(
            (false, "Receive", "Goods come in here once the order is placed: submit it, have it approved, then Place it."));
        await form.SubmitCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Number, form.Status, form.CanDecide, form.CanEditLines).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Submitted, false, false));
        form.ReceiveNotYetText.Should().Be("Goods come in here once the order is approved and placed.");
        using var managerView = await ViewAsync(manager, w.ManagerUser);
        managerView.OpenRecord(form.EditingId);
        await Settle.UntilAsync(managerView.Form!, () => managerView.Form!.AreDetailsReady && managerView.Form.EditingId == form.EditingId);
        managerView.Form!.CanDecide.Should().BeTrue();
        await managerView.Form.ApproveCommand.ExecuteAsync();
        managerView.Form.ErrorMessage.Should().BeNull();
        await buyerView.LoadCommand.ExecuteAsync();
        await buyerView.Form!.WhenIdleAsync();

        (buyerView.Form.Status, buyerView.Form.CanConfirmPrices).Should().Be((PurchaseOrderStatus.Approved, true));
        buyerView.List.Tree.Folder(PurchaseOrdersState.ApprovedFolder).Children.Should().ContainSingle();
        buyerView.Form.DeleteCommand.CanExecute().Should().BeFalse("only an administrator deletes a numbered order");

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
    public Task A_VAT_registered_suppliers_line_is_taxed_discounted_and_saved_and_Copy_starts_a_new_draft_like_it() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var mills = (await UseCase<ISupplierEditor>(buyer).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(mills with { IsVatRegistered = true }, mills.UpdatedAt), Cancellation);
        using var view = await ViewAsync(buyer, w.BuyerUser);

        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Location!.Id.Should().Be(Location.WarehouseId, "a new order is received into the shop's default place");
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        form.Supplier = form.Choices.Suppliers.Single();
        line.IsTaxable.Should().BeTrue("Mills Co is registered for VAT");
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
        (saved.TaxRate, saved.LocationId, saved.Lines.Single().IsTaxable, saved.Lines.Single().Discount).Should().Be((12m, (int?)Location.WarehouseId, true, 10m));

        await form.CopyCommand.ExecuteAsync();
        var copy = view.Form!;
        (copy.EditingId, copy.HasUnsavedChanges, copy.Supplier?.Name).Should().Be((0, true, "Mills Co"));
        copy.Lines.Single().Should().Match<PurchaseOrderLineRow>(l => l.LineId == 0 && l.Quantity == 4m && l.Discount == 10m && l.IsDiscountPercent && l.IsTaxable);
        copy.Total.Should().Be(5040m);
    });

    [Test]
    public Task Reorder_stock_makes_a_draft_that_opens_and_once_placed_its_Receive_tab_brings_part_in_and_its_Return_tab_sends_some_back() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        using var view = await ViewAsync(buyer, w.BuyerUser);

        await view.Reorder.LoadCommand.ExecuteAsync();
        view.Reorder.Rows.Single().Should().Match<ReorderRow>(r => r.IsPicked && r.Quantity == 4m);
        await view.Reorder.MakeCommand.ExecuteAsync();
        view.Reorder.ErrorMessage.Should().BeNull();
        await view.Form!.WhenIdleAsync();
        await Settle.UntilAsync(view.Form, () => view.Form.AreDetailsReady && view.Form.EditingId != 0);
        var id = view.Form.EditingId;
        view.Form.Lines.Single().Quantity.Should().Be(4m);
        var draft = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SubmitAsync(new PurchaseOrderSaveRequest(draft, draft.UpdatedAt), Cancellation);
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).PlaceAsync(new PurchaseOrderStep(id, approved.UpdatedAt), Cancellation);

        await view.LoadCommand.ExecuteAsync();
        var form = view.Form;
        await Settle.UntilAsync(form, () => form.AreDetailsReady && form.Status == PurchaseOrderStatus.Placed);
        (form.ShowsReceiveTab, form.CanReceive, form.ReceiveTabText, form.ReceiveNotYetText).Should().Be((true, true, "Receive (0%)", (string?)null));
        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLines.Single().Should().Match<ReceiptLineRow>(l =>
            l.Quantity == 4m && l.Unit!.Abbreviation == "sk" && l.OrderLineId == form.Lines.Single().LineId && l.Location!.Id == Location.WarehouseId);
        await form.UndoCommand.ExecuteAsync();
        form.ReceiveLines.Should().BeEmpty("Auto Fill is a step in the form's undo");
        await form.RedoCommand.ExecuteAsync();
        form.ReceiveLines.Single().Quantity = 3m;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (form.HasUnsavedChanges, form.ReceiveLines.Single().Quantity).Should().Be((false, (decimal?)3m), "the draft is read back as saved");
        await form.ReceiveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("RR-2026-0001 is posted. The rest of PO-2026-0001 is still to come: if it won't, complete the order.");
        (form.Status, form.ReceiveTabText, form.ReceiveLines.Count, form.Received.Single().Quantity).Should().Be((PurchaseOrderStatus.PartlyReceived, "Receive (75%)", 0, 3m));
        form.ReceivedTextOf(form.Lines.Single()).Should().Be("3 of 4");
        var adminUser = await SeedUserAsync("admin", isAdministrator: true);
        using (var admin = UseCasesAs(adminUser))
        using (var adminView = await ViewAsync(admin, Signed(adminUser)))
        {
            adminView.OpenRecord(form.EditingId);
            await Settle.UntilAsync(adminView.Form!, () => adminView.Form!.AreDetailsReady && adminView.Form.Received.Count > 0);
            adminView.Form!.DeleteCommand.CanExecute().Should().BeFalse("goods have come against it, so even an administrator keeps it");
        }

        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.List.Tree.Folder(PurchaseOrdersState.OpenFolder).Children.Count == 1);
        ((FormLeafNode)view.List.Tree.Folder(PurchaseOrdersState.OpenFolder).Children.Single()).Entry.Caption.Should().EndWith("Mills Co · 75% received");
        form = view.Form;
        await Settle.UntilAsync(form, () => form.AreDetailsReady);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);

        form.CanReturn.Should().BeTrue();
        var lot = form.ReturnLotChoices.Single();
        lot.Text.Should().Be("RR-2026-0001 · Flour · RR-2026-0001/1 · Warehouse (75 kg)");
        var back = form.NewReturnLine();
        form.ReturnLines.Add(back);
        (back.LocationId, back.Sublocation) = (lot.Lot.LocationId, lot.Lot.Sublocation);
        back.ReceiptLineId = lot.Lot.ReceiptLineId;
        back.Quantity.Should().Be(75m, "a lot picked starts with all of it that can go back");
        back.Quantity = 25m;
        form.ReturnReason = "Wet sacks";
        await form.ReturnCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("RTV-2026-0001 is posted: the goods are out of stock, back to the supplier.");
        (form.Status, form.ReturnLines.Count, form.Returned.Single().Quantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 0, 25m));
        form.ReceivedTextOf(form.Lines.Single()).Should().Be("3 of 4, 1 back");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m);

        var halfTyped = form.NewReturnLine();
        form.ReturnLines.Add(halfTyped);
        halfTyped.Quantity = 5m;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be("Line 1: pick the lot of PO-2026-0001 that goes back.", "Save keeps both tabs as typed");
        await form.AutoFillCommand.ExecuteAsync();
        form.ReceiveLines.Single().Quantity = 2m;
        string? asked = null;
        using (form.ConfirmDelete.RegisterHandler(q =>
        {
            asked = q.Input;
            q.SetOutput(true);
        }))
        {
            await form.ReceiveCommand.ExecuteAsync();
        }

        asked.Should().StartWith("More than was ordered: 1 sk of Flour (line 1). Receive these into stock?");
        form.ErrorMessage.Should().BeNull("a Return line half typed, never saved, doesn't stop Receive");
        (form.Status, form.ReceivedTextOf(form.Lines.Single())).Should().Be((PurchaseOrderStatus.Received, "5 of 4, 1 back"));
        (form.ReturnLines.Single().Quantity, form.HasUnsavedChanges).Should().Be(((decimal?)5m, true), "what's typed on the Return tab stays, still to save");
    });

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

    private sealed record World(ServiceProvider Buyer, ServiceProvider Manager, SignedInUser BuyerUser, SignedInUser ManagerUser, int Flour);

    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true, approve: true),
        ]);
        var managerUser = await SeedUserAsync("manager", rights: [Right(AccessArea.PurchaseOrders, approve: true)]);
        // The real clock: on a fixed one, a save on one PC stamps the time the other's form took, and nothing shows as saved since.
        var buyer = UseCasesAs(buyerUser);
        var manager = UseCasesAs(managerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, Location.WarehouseId, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return new World(buyer, manager, Signed(buyerUser), Signed(managerUser), flour);
    }

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit, r.CanApprove))]);
}
