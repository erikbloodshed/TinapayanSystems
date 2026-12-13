using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Receiving;

/// <summary>The Receiving view (ReceivingState, FormsList, ReceiptForm), over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReceivingStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));

    [Test]
    public Task A_new_receipts_line_starts_from_its_item_and_posting_brings_it_into_stock() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        using var view = await LoadedAsync(services);

        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        view.List.Tree.PendingForm.Should().NotBeNull("the new receipt has its row in Drafts until it's saved");
        view.List.Tree.Folder(ReceivingState.DraftsFolder).Count.Should().Be(0, "a new form isn't counted until it's saved");
        form.ReceivedOn.Should().Be(new DateOnly(2026, 12, 9));
        form.Supplier = form.Choices.Suppliers.Single();
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single(i => i.Name == "Flour");
        form.Lines.Add(line);
        (line.Unit?.Abbreviation, line.Location?.Name, line.Sublocation, line.ExpiryDate).Should().Be(("sk", "Warehouse", "A1", (DateOnly?)new DateOnly(2027, 3, 9)));
        line.Quantity = 3m;
        form.StandardTextOf(line).Should().Be("75 kg");
        await form.PostCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Number, form.IsPosted, form.HasUnsavedChanges).Should().Be(("RR-2026-0001", true, false));
        form.SaveCommand.CanExecute().Should().BeFalse("a posted receipt only shows");
        view.List.Tree.Folder(ReceivingState.PostedFolder).Children.OfType<FormLeafNode>().Single().Title.Should().Be("RR-2026-0001");
        var flour = view.Choices.Items.Single(i => i.Name == "Flour").Id;
        (await UseCase<IStockQueries>(services).GetItemStockAsync(flour, Cancellation)).Total.Should().Be(75m);
    });

    [Test]
    public Task A_draft_is_saved_without_a_number_opened_again_and_deleted() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        using var view = await LoadedAsync(services);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Supplier = form.Choices.Suppliers.Single();
        var line = form.NewLine();
        (line.Item, line.Quantity) = (form.Choices.Items.Single(i => i.Name == "Sugar"), 10m);
        form.Lines.Add(line);

        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        var id = form.EditingId;
        view.List.Tree.Folder(ReceivingState.DraftsFolder).Children.OfType<FormLeafNode>().Single().Entry.Should().Match<FormListEntry>(e => e.Id == id && e.Title == "Draft");
        using var _ = view.ConfirmDelete.RegisterHandler(question => question.SetOutput(true));
        await form.DeleteCommand.ExecuteAsync();

        view.Tabs.All.Should().BeEmpty("the deleted draft's tab closes");
        (await UseCase<IReceiptQueries>(services).ListAsync(Cancellation)).Should().BeEmpty();
    });

    [Test]
    public Task A_refused_post_says_why_and_keeps_whats_typed() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        using var view = await LoadedAsync(services);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Supplier = form.Choices.Suppliers.Single();
        var line = form.NewLine();
        (line.Item, line.Quantity) = (form.Choices.Items.Single(i => i.Name == "Flour"), 2m);
        line.ExpiryDate = null;
        form.Lines.Add(line);

        await form.PostCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("Line 1: Flour expires. Type its lot's expiry date.");
        (form.IsPosted, form.Lines.Single().Quantity).Should().Be((false, (decimal?)2m));
    });

    private static async Task<ReceivingState> LoadedAsync(ServiceProvider services)
    {
        var view = new ReceivingState(UseCase<IReceiptQueries>(services), UseCase<IReceiptEditor>(services), new CurrentUserState(), Clock, new LoggerConfiguration().CreateLogger());
        view.ConfirmDelete.RegisterHandler(question => question.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private async Task<ServiceProvider> KeeperAsync()
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights:
            [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Receiving, edit: true)]), Clock);
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(Item("F1", "Flour", kg) with
        {
            PurchasingUnitId = sack, PurchasingFactor = 25m, TracksExpiry = true, ShelfLifeDays = 90, DefaultLocationId = Location.WarehouseId, DefaultSublocation = "A1",
        }, null), Cancellation);
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(Item("S1", "Sugar", kg), null), Cancellation);
        return services;
    }

    private static ItemDetail Item(string code, string name, int unit) =>
        new(0, code, name, null, null, unit, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []);
}
