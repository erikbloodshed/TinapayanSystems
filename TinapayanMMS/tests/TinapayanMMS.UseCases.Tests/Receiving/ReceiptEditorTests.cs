using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Receiving;

/// <summary>Receiving (docs/adr/0022, 0023, 0024): a draft, then posted into stock, numbered, never to change.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReceiptEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Posting_numbers_the_receipt_and_brings_its_accepted_lines_into_stock_in_standard_units()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        var editor = UseCase<IReceiptEditor>(services);

        var id = await editor.PostAsync(new ReceiptSaveRequest(Receipt(w.Mills,
            Line(w.Flour, w.Sack, 3m, "L1", new DateOnly(2027, 3, 1), "A1"),
            Line(w.Flour, w.Kg, 5m, "", new DateOnly(2027, 3, 1), "A1") with { IsRejected = true, RejectReason = "Wet" },
            Line(w.Sugar, w.Kg, 12.5m, "", null, "")), null), Cancellation);

        var posted = await UseCase<IReceiptQueries>(services).GetAsync(id, Cancellation);
        (posted.Number, posted.Status, posted.PostedBy).Should().Be(("RR-2026-0001", ReceiptStatus.Posted, "keeper (test)"));
        posted.Lines[0].StandardQuantity.Should().Be(75m);
        posted.Lines[2].LotNumber.Should().Be("RR-2026-0001/3", "a line with no lot number takes the receipt's number and its own");
        var flour = await UseCase<IStockQueries>(services).GetItemStockAsync(w.Flour, Cancellation);
        flour.Total.Should().Be(75m, "the rejected line came in for nothing");
        flour.Lots.Single().Should().Match<StockLotLine>(l => l.LotNumber == "L1" && l.Place == "Warehouse/A1");
        (await UseCase<IItemQueries>(services).GetAsync(w.Flour, Cancellation)).LastSupplierId.Should().Be(w.Mills);
        services.GetRequiredService<RecordedChanges>().Published.Should().Contain([(ChangeArea.Receiving, (long)id), (ChangeArea.Stock, 0L), (ChangeArea.Items, (long)w.Flour)]);
    }

    [Test]
    public async Task A_draft_takes_no_number_and_numbers_run_on_without_gaps()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        var editor = UseCase<IReceiptEditor>(services);

        var draft = await editor.SaveAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Kg, 1m, "", null, "")), null), Cancellation);
        var first = await editor.PostAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Kg, 1m, "", null, "")), null), Cancellation);
        var stored = await UseCase<IReceiptQueries>(services).GetAsync(draft, Cancellation);
        var second = await editor.PostAsync(new ReceiptSaveRequest(stored, stored.UpdatedAt), Cancellation);

        stored.Number.Should().BeNull();
        (await UseCase<IReceiptQueries>(services).ListAsync(Cancellation)).Where(r => r.Id == first || r.Id == second).Select(r => r.Number)
            .Should().BeEquivalentTo(["RR-2026-0001", "RR-2026-0002"]);
    }

    [Test]
    public async Task A_posted_receipt_never_changes_and_isnt_deleted()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        var editor = UseCase<IReceiptEditor>(services);
        var id = await editor.PostAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Kg, 1m, "", null, "")), null), Cancellation);
        var posted = await UseCase<IReceiptQueries>(services).GetAsync(id, Cancellation);

        var saving = () => editor.SaveAsync(new ReceiptSaveRequest(posted, posted.UpdatedAt), Cancellation);
        var deleting = () => editor.DeleteAsync(id, Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("A posted receipt never changes.*");
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("A posted receipt never changes.*");
    }

    [Test]
    public async Task A_line_of_an_expiring_item_needs_its_expiry_and_a_unit_of_its_own()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        var editor = UseCase<IReceiptEditor>(services);

        var noExpiry = () => editor.SaveAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Flour, w.Kg, 1m, "", null, "")), null), Cancellation);
        var otherUnit = () => editor.SaveAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Sack, 1m, "", null, "")), null), Cancellation);

        await noExpiry.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: Flour expires. Type its lot's expiry date.");
        await otherUnit.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: Sugar isn't counted in that unit.*");
    }

    [Test]
    public async Task The_stock_card_runs_a_balance_and_the_standard_unit_stays_once_stock_moved()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        await UseCase<IReceiptEditor>(services).PostAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Kg, 10m, "", null, ""), Line(w.Sugar, w.Kg, 4m, "", null, "")), null), Cancellation);

        var card = await UseCase<IStockQueries>(services).GetStockCardAsync(w.Sugar, Cancellation);
        var sugar = await UseCase<IItemQueries>(services).GetAsync(w.Sugar, Cancellation);
        var changing = () => UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(sugar with { StandardUnitId = w.Sack }, sugar.UpdatedAt), Cancellation);

        card.Select(l => (l.In, l.Balance, l.FormNumber)).Should().Equal((10m, 10m, "RR-2026-0001"), (4m, 14m, "RR-2026-0001"));
        await changing.Should().ThrowAsync<BusinessRuleException>().WithMessage("Sugar has stock moved in its standard unit*");
    }

    [Test]
    public async Task A_location_holding_stock_stays_in_use()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        await UseCase<IReceiptEditor>(services).PostAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Kg, 1m, "", null, "")), null), Cancellation);
        var warehouse = (await UseCase<ILocationEditor>(services).GetAllAsync(Cancellation)).Single();

        var closing = () => UseCase<ILocationEditor>(services).SaveAsync(new([], [warehouse with { IsActive = false }], []), Cancellation);

        await closing.Should().ThrowAsync<BusinessRuleException>().WithMessage("Warehouse holds stock, so it stays in use.*");
    }

    [Test]
    public async Task Receiving_needs_its_rights()
    {
        var (services, w) = await WorldAsync();
        using var _ = services;
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Receiving)]));

        var posting = () => UseCase<IReceiptEditor>(viewer).PostAsync(new ReceiptSaveRequest(Receipt(w.Mills, Line(w.Sugar, w.Kg, 1m, "", null, "")), null), Cancellation);

        await posting.Should().ThrowAsync<NoRightException>();
        (await UseCase<IReceiptQueries>(viewer).ListAsync(Cancellation)).Should().BeEmpty();
    }

    private sealed record World(int Kg, int Sack, int Flour, int Sugar, int Mills);

    private static ReceiptDetail Receipt(int supplier, params ReceiptLineDetail[] lines) =>
        new(0, null, ReceiptStatus.Draft, Today, supplier, "DR-77", null, null, null, null, lines);

    private static ReceiptLineDetail Line(int item, int unit, decimal quantity, string lot, DateOnly? expiry, string sublocation) =>
        new(item, unit, quantity, lot, expiry, Location.WarehouseId, sublocation, null, false, null);

    private async Task<(ServiceProvider Services, World World)> WorldAsync()
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights:
            [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Receiving, edit: true)]));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(Item("F1", "Flour", kg) with { PurchasingUnitId = sack, PurchasingFactor = 25m, TracksExpiry = true }, null), Cancellation);
        var sugar = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(Item("S1", "Sugar", kg), null), Cancellation);
        return (services, new World(kg, sack, flour, sugar, mills));
    }

    private static ItemDetail Item(string code, string name, int unit) =>
        new(0, code, name, null, null, unit, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []);
}
