using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Tests.StockControl;

/// <summary>Stock Control over the wire: wastage and adjustments, count sheets and transfers, the keeper and QA on PCs of their own.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockControlWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    /// <summary>A network that fails once the server has answered (docs/adr/0054): what was asked is done, and the app never hears.</summary>
    private sealed class LosesAnswers(HttpMessageHandler server) : DelegatingHandler(server)
    {
        public bool Loses { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var answer = await base.SendAsync(request, cancellationToken);
            if (!Loses)
            {
                return answer;
            }

            answer.Dispose();
            throw new HttpRequestException("The connection was closed.");
        }
    }

    [Test]
    public async Task Wastage_posted_again_as_the_network_lost_its_answer_leaves_stock_once_and_changed_since_is_told_so()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        LosesAnswers? network = null;
        using var store = NewPc(through: server => network = new LosesAnswers(server));
        await On<ISignIn>(store).SignInAsync(new SignInRequest("admin", TestPassword, "STORE"), Cancellation);
        await On<IUnitOfMeasureEditor>(store).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await On<IUnitOfMeasureEditor>(store).GetAllAsync(Cancellation)).Single().Id;
        var mills = await On<ISupplierEditor>(store).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await On<IItemEditor>(store).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        await ReceiveOnAnOrderAsync(On<IPurchaseOrderStockEditor>(store), mills, Today, Came(flour, kg, 50m, Location.WarehouseId, "A1", null));
        var wastage = new StockAdjustmentDetail(0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(flour, Location.WarehouseId, "A1", 0m, -2m, WastageReason.Damaged)]);
        var request = new StockAdjustmentSaveRequest(wastage, null, Guid.NewGuid());

        network!.Loses = true;
        var lost = () => On<IStockAdjustmentEditor>(store).PostAsync(request, Cancellation);
        await lost.Should().ThrowAsync<ServerUnreachableException>();
        network.Loses = false;
        var id = await On<IStockAdjustmentEditor>(store).PostAsync(request, Cancellation);
        var changed = () => On<IStockAdjustmentEditor>(store).PostAsync(request with { Adjustment = wastage with { Remarks = "Torn sack" } }, Cancellation);

        (await On<IStockAdjustmentQueries>(store).ListAsync(AdjustmentKind.Wastage, Cancellation)).Should().ContainSingle().Which.Id.Should().Be(id);
        (await On<IStockQueries>(store).GetItemStockAsync(flour, Cancellation)).Total.Should().Be(48m);
        await changed.Should().ThrowAsync<SavedSinceException>().WithMessage("Already saved, without your last changes. Open it from the list.");
    }

    [Test]
    public async Task Wastage_adjustments_counts_and_transfers_go_over_the_wire()
    {
        await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.StockControl, edit: true),
        ]);
        using var store = NewPc();
        await On<ISignIn>(store).SignInAsync(new SignInRequest("keeper", TestPassword, "STORE"), Cancellation);
        await On<IUnitOfMeasureEditor>(store).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await On<IUnitOfMeasureEditor>(store).GetAllAsync(Cancellation)).Single().Id;
        await On<ILocationEditor>(store).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var mills = await On<ISupplierEditor>(store).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await On<IItemEditor>(store).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        await ReceiveOnAnOrderAsync(On<IPurchaseOrderStockEditor>(store), mills, Today, Came(flour, kg, 50m, Location.WarehouseId, "A1", null));
        var choices = await On<IStockControlQueries>(store).GetChoicesAsync(Cancellation);
        var chiller = choices.Locations.Single(l => l.Name == "Chiller").Id;

        var wastage = new StockAdjustmentDetail(0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, "Torn sack", null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(flour, Location.WarehouseId, "A1", 0m, -2m, WastageReason.Damaged)]);
        var deleted = await On<IStockAdjustmentEditor>(store).SaveAsync(new StockAdjustmentSaveRequest(wastage, null), Cancellation);
        await On<IStockAdjustmentEditor>(store).DeleteAsync(deleted, Cancellation);
        await On<IStockAdjustmentEditor>(store).PostAsync(new StockAdjustmentSaveRequest(wastage, null), Cancellation);
        var oldApp = await store.GetRequiredService<ServerConnection>().PostAsync("/api/v1/stock-adjustments/submit",
            new StockAdjustmentSaveRequest(wastage with { Kind = AdjustmentKind.Adjustment }, null), StockControlWireJson.Default.StockAdjustmentSaveRequest, StockControlWireJson.Default.IdResult, Cancellation);

        var line = new CountSheetLineDetail(flour, Location.WarehouseId, "A1", 48m, null);
        var sheet = new CountSheetDetail(0, null, CountSheetStatus.InProgress, Today, null, null, null, null, null, null, [line]);
        var cancelled = await On<ICountSheetEditor>(store).SaveAsync(new CountSheetSaveRequest(sheet, null), Cancellation);
        await On<ICountSheetEditor>(store).CancelAsync(new CountSheetStep(cancelled, (await On<ICountSheetQueries>(store).GetAsync(cancelled, Cancellation)).UpdatedAt), Cancellation);
        var cs = await On<ICountSheetEditor>(store).SaveAsync(new CountSheetSaveRequest(sheet, null), Cancellation);
        var started = await On<ICountSheetQueries>(store).GetAsync(cs, Cancellation);
        await On<ICountSheetEditor>(store).CompleteAsync(
            new CountSheetSaveRequest(sheet with { Id = cs, CompletedOn = Today, Lines = [line with { Counted = 47m }] }, started.UpdatedAt), Cancellation);

        var transfer = new StockTransferDetail(0, null, ReceiptStatus.Draft, Today, null, null, null, null,
            [new StockTransferLineDetail(flour, Location.WarehouseId, "A1", chiller, "C1", 7m)]);
        var draft = await On<IStockTransferEditor>(store).SaveAsync(new StockTransferSaveRequest(transfer, null), Cancellation);
        await On<IStockTransferEditor>(store).DeleteAsync(draft, Cancellation);
        var st = await On<IStockTransferEditor>(store).PostAsync(new StockTransferSaveRequest(transfer, null), Cancellation);

        (await On<IStockAdjustmentQueries>(store).ListAsync(AdjustmentKind.Wastage, Cancellation)).Single().Should().Match<StockAdjustmentSummary>(
            a => a.Number == "WR-2026-0001" && a.Status == AdjustmentStatus.Posted && a.CreatedBy == "keeper (test)");
        (await On<IStockAdjustmentQueries>(store).GetAsync((int)oldApp.Id, Cancellation)).Should().Match<StockAdjustmentDetail>(
            a => a.Status == AdjustmentStatus.Draft && a.Number == null, "an application from before submits it, and it is saved a draft");
        var completed = await On<ICountSheetQueries>(store).GetAsync(cs, Cancellation);
        completed.CompletedOn.Should().Be(Today);
        completed.Posted.Should().Equal(new CountPosted(flour, Location.WarehouseId, "A1", -1m));
        await On<ICountSheetEditor>(store).ReopenAsync(new CountSheetStep(cs, completed.UpdatedAt), Cancellation);
        var reopened = await On<ICountSheetQueries>(store).GetAsync(cs, Cancellation);
        reopened.Status.Should().Be(CountSheetStatus.InProgress);
        await On<ICountSheetEditor>(store).CompleteAsync(new CountSheetSaveRequest(reopened, reopened.UpdatedAt), Cancellation);
        (await On<ICountSheetQueries>(store).ListAsync(Cancellation)).Select(s => (s.Number, s.Status))
            .Should().BeEquivalentTo([("CS-2026-0001", CountSheetStatus.Cancelled), ("CS-2026-0002", CountSheetStatus.Completed)]);
        (started.Lines.Single().Snapshot, started.Lines.Single().Sublocation).Should().Be((48m, "A1"));
        (await On<IStockTransferQueries>(store).GetAsync(st, Cancellation)).Should().Match<StockTransferDetail>(t => t.Number == "ST-2026-0001" && t.Lines.Single().ToSublocation == "C1");
        (await On<IStockControlQueries>(store).GetChoicesAsync(Cancellation)).Places.Select(p => (p.Location, p.Quantity))
            .Should().BeEquivalentTo([("Warehouse", 40m), ("Chiller", 7m)], "50, less 2 wasted, less the 1 the count found missing, 7 of it moved");
    }
}
