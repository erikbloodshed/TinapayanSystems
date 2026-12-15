using System.Net;
using System.Text.Json.Serialization.Metadata;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Production;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Tests.Production;

/// <summary>
/// TinapayanBMS at the warehouse's door (docs/adr/0038), over the wire as it calls: what its key opens and what it doesn't,
/// the stock it's told of, and a requisition filed, approved, released and partly sent back by the warehouse's own people.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductionDeskWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    private const int RmsFlour = 101;

    private static readonly DateOnly Today = new(2026, 12, 14);

    [Test]
    public async Task A_key_opens_production_s_calls_alone_and_a_session_doesnt_open_them()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        using var stranger = NewCaller("mms-not-a-key");
        using var nobody = NewCaller(null);

        (await GetAsync(bms, "status", ProductionWireJson.Default.ProductionStatus)).Should().BeEquivalentTo(new { Name = "TinapayanMMS", Department = "Production" });
        foreach (var path in new[] { "/api/v1/items", "/api/v1/requisitions", "/api/v1/releases/plan/1", "/api/v1/server/backups", "/api/v1/server/app-keys", "/api/v1/accounts/me" })
        {
            (await bms.GetAsync(new Uri(path, UriKind.Relative), Cancellation)).StatusCode.Should().BeOneOf([HttpStatusCode.Unauthorized, HttpStatusCode.NotFound], path);
        }

        foreach (var refused in new[] { stranger, nobody })
        {
            var answer = await refused.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation);
            answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await answer.Content.ReadAsStringAsync(Cancellation)).Should().Contain("Connected Apps");
        }

        using var signedIn = NewCaller(null);
        signedIn.DefaultRequestHeaders.Add("Authorization", "Bearer " + shop.AdministratorsToken);
        (await signedIn.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "production's calls are for a key");
    }

    [Test]
    public async Task A_removed_key_opens_nothing_and_neither_does_one_whose_user_is_no_longer_active()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var keys = On<IAppKeys>(shop.Office);
        var listed = (await keys.ListAsync(Cancellation)).Single();
        (listed.Name, listed.User, listed.Department, listed.LastUsedAt).Should().Be(("TinapayanBMS", "bms (test)", "Production", null));
        await GetAsync(bms, "status", ProductionWireJson.Default.ProductionStatus);
        (await keys.ListAsync(Cancellation)).Single().LastUsedAt.Should().NotBeNull();

        var user = (await On<IUserEditor>(shop.Office).ListAsync(Cancellation)).Single(u => u.UserName == "bms");
        await On<IUserEditor>(shop.Office).SaveAsync(new UserSaveRequest(user.Id, user.UserName, user.FullName, false, false, user.Rights, null, user.UpdatedAt), Cancellation);
        (await bms.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        user = (await On<IUserEditor>(shop.Office).ListAsync(Cancellation)).Single(u => u.UserName == "bms");
        await On<IUserEditor>(shop.Office).SaveAsync(new UserSaveRequest(user.Id, user.UserName, user.FullName, false, true, user.Rights, null, user.UpdatedAt), Cancellation);
        await keys.RemoveAsync(listed.Id, Cancellation);
        (await bms.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task A_key_is_made_only_for_a_user_of_the_app_s_own_and_once_for_each_app()
    {
        var shop = await ShopAsync();
        var keys = On<IAppKeys>(shop.Office);
        var people = await On<IUserEditor>(shop.Office).ListAsync(Cancellation);
        var department = (await On<IDepartmentEditor>(shop.Office).GetAllAsync(Cancellation)).Single().Id;

        var forAnAdministrator = () => keys.CreateAsync(new AppKeyRequest("Another", people.Single(u => u.IsAdministrator).Id, department), Cancellation);
        var withoutTheRights = () => keys.CreateAsync(new AppKeyRequest("Another", people.Single(u => u.UserName == "warehouse").Id, department), Cancellation);
        var again = () => keys.CreateAsync(new AppKeyRequest("tinapayanbms", people.Single(u => u.UserName == "bms").Id, department), Cancellation);

        await forAnAdministrator.Should().ThrowAsync<Exception>().WithMessage("*Add a user for the app alone*");
        await withoutTheRights.Should().ThrowAsync<Exception>().WithMessage("*Add a user for the app alone*");
        await again.Should().ThrowAsync<Exception>().WithMessage("*has a key already*");
    }

    [Test]
    public async Task Stock_is_what_s_in_date_on_the_day_with_what_s_promised_beside_it()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);

        var today = (await StockAsync(bms, Today)).Single();
        var later = (await StockAsync(bms, Today.AddDays(40))).Single();

        today.Should().Be(new ProductionStock(RmsFlour, "Bread Flour", "g", 25000m, 0m));
        later.InStock.Should().Be(20000m, "a lot expires before then");
        var filed = await FileAsync(bms, Guid.NewGuid(), 6000m);
        await ApproveAsync(shop, filed, 6000m);
        (await StockAsync(bms, Today)).Single().Promised.Should().Be(6000m);
        (await GetAsync(bms, $"stock?inDateOn={Today:yyyy-MM-dd}&besides={filed.SourceId}", ProductionWireJson.Default.IReadOnlyListProductionStock)).Single().Promised.Should().Be(0m, "that's set aside for the one who asks");
    }

    [Test]
    public async Task A_requisition_sent_twice_is_filed_once_then_approved_released_and_what_never_came_sent_back_as_a_draft()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var id = Guid.NewGuid();

        var filed = await FileAsync(bms, id, 8000m);
        var again = await FileAsync(bms, id, 8000m);

        (filed.Number, filed.Status, again.Number).Should().Be(("MRS-2026-0001", RequisitionStatus.Submitted, "MRS-2026-0001"));
        var listed = (await On<IRequisitionQueries>(shop.Office).ListAsync(Cancellation)).Should().ContainSingle().Subject;
        (listed.Department, listed.CreatedBy).Should().Be(("Production", "bms (test)"));
        (await On<IRequisitionQueries>(shop.Office).GetAsync(listed.Id, Cancellation)).Remarks.Should().StartWith("Asked for by Ana Cruz in TinapayanBMS.");

        await ApproveAsync(shop, filed, 7000m);
        await ReleaseAsync(shop, listed.Id);
        var released = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);

        (released.Status, released.DecidedBy).Should().Be((RequisitionStatus.Released, "warehouse (test)"));
        released.Lines.Single().Should().Be(new ProductionRequisitionLine(RmsFlour, "Bread Flour", "g", 8000m, 7000m, 7000m));
        released.Released.Select(l => (l.ReleaseNumber, l.RmsMaterialId, l.LotNumber, l.ExpiryDate, l.Quantity)).Should().Equal(
            ("MIS-2026-0001", RmsFlour, "SOON", Today.AddDays(30), 5000m), ("MIS-2026-0001", RmsFlour, "LATE", Today.AddDays(90), 2000m));

        var back = new ProductionReturn(id, Today, "Ben Reyes", [new ProductionReturnLine(released.Released[1].ReleaseLineId, 150m)]);
        var returnId = Guid.NewGuid();
        (await PutAsync(bms, $"returns/{returnId}", back, ProductionWireJson.Default.ProductionReturn)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PutAsync(bms, $"returns/{returnId}", back, ProductionWireJson.Default.ProductionReturn)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var draft = (await On<IStoresReturnQueries>(shop.Office).ListAsync(Cancellation)).Should().ContainSingle().Subject;
        (draft.Status, draft.Number, draft.Department).Should().Be((ReceiptStatus.Draft, null, "Production"));
        (await StockAsync(bms, Today)).Single().InStock.Should().Be(18000m, "a draft puts nothing back until the warehouse posts it");
        (await On<IStoresReturnQueries>(shop.Office).GetAsync(draft.Id, Cancellation)).Remarks.Should().Contain("MRS-2026-0001").And.Contain("Ben Reyes");
    }

    [Test]
    public async Task A_requisition_is_cancelled_or_closed_short_once_something_is_released_against_it()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var (dropped, taken) = (Guid.NewGuid(), Guid.NewGuid());
        await FileAsync(bms, dropped, 1000m);
        var second = await FileAsync(bms, taken, 30000m);
        await ApproveAsync(shop, second, 30000m);
        await ReleaseAsync(shop, (await On<IRequisitionQueries>(shop.Office).ListAsync(Cancellation)).Single(r => r.Number == second.Number).Id);

        var cancelled = await CancelAsync(bms, dropped);
        var again = await CancelAsync(bms, dropped);
        var begun = await CancelAsync(bms, taken);

        (cancelled.StatusCode, again.StatusCode).Should().Be((HttpStatusCode.OK, HttpStatusCode.OK));
        (await cancelled.Content.ReadFromJsonAsync(ProductionWireJson.Default.ProductionRequisition, Cancellation))!.Reason.Should().Be("The schedule was revised");
        var closed = (await begun.Content.ReadFromJsonAsync(ProductionWireJson.Default.ProductionRequisition, Cancellation))!;
        (closed.Status, closed.Lines.Single().Released).Should().Be((RequisitionStatus.ClosedShort, 25000m), "there were 25 kg to release of the 30 asked for");
    }

    [Test]
    public async Task A_material_MMS_lacks_or_keeps_in_another_unit_is_named_and_nothing_is_filed()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);

        var lacking = await PutAsync(bms, $"requisitions/{Guid.NewGuid()}", Request([new(RmsFlour, "Bread Flour", "g", 1m), new(7, "Saffron", "g", 1m), new(8, "Anise", "g", 1m)]), ProductionWireJson.Default.ProductionRequest);
        var otherUnit = await PutAsync(bms, $"requisitions/{Guid.NewGuid()}", Request([new(RmsFlour, "Bread Flour", "kg", 1m)]), ProductionWireJson.Default.ProductionRequest);

        (await lacking.Content.ReadFromJsonAsync(WireJson.Default.ApiError, Cancellation))!.Error.Should().Contain("Saffron, Anise").And.NotContain("Flour");
        (await otherUnit.Content.ReadFromJsonAsync(WireJson.Default.ApiError, Cancellation))!.Error.Should().Contain("Bread Flour (g in MMS, kg in TinapayanRMS)");
        (await On<IRequisitionQueries>(shop.Office).ListAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task An_item_kept_in_kilograms_as_the_import_makes_it_is_told_and_asked_for_in_grams()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        await On<IUnitOfMeasureEditor>(shop.Office).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kilogram = (await On<IUnitOfMeasureEditor>(shop.Office).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Items.ExecuteUpdateAsync(set => set.SetProperty(i => i.StandardUnitId, kilogram), Cancellation);
            await dbContext.StockLevels.ExecuteUpdateAsync(set => set.SetProperty(s => s.Quantity, s => s.Quantity / 1000m), Cancellation);
        }

        (await StockAsync(bms, Today)).Single().Should().Be(new ProductionStock(RmsFlour, "Bread Flour", "g", 25000m, 0m));
        var id = Guid.NewGuid();
        var filed = await FileAsync(bms, id, 7067.53m);
        var inMms = await On<IRequisitionQueries>(shop.Office).GetAsync((await On<IRequisitionQueries>(shop.Office).ListAsync(Cancellation)).Single().Id, Cancellation);
        await ApproveAsync(shop, filed, 7.0676m);
        await ReleaseAsync(shop, inMms.Id);
        var released = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);
        var back = new ProductionReturn(id, Today, "Ben Reyes", [new ProductionReturnLine(released.Released[1].ReleaseLineId, 150m), new ProductionReturnLine(released.Released[0].ReleaseLineId, 0.01m)]);
        (await PutAsync(bms, $"returns/{Guid.NewGuid()}", back, ProductionWireJson.Default.ProductionReturn)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        inMms.Lines.Single().Quantity.Should().Be(7.0676m, "up to the next 0.1 g, never less than asked for");
        released.Lines.Single().Should().Be(new ProductionRequisitionLine(RmsFlour, "Bread Flour", "g", 7067.6m, 7067.6m, 7067.6m));
        released.Released.Select(l => l.Quantity).Should().Equal(5000m, 2067.6m);
        var draft = (await On<IStoresReturnQueries>(shop.Office).ListAsync(Cancellation)).Single();
        (await On<IStoresReturnQueries>(shop.Office).GetAsync(draft.Id, Cancellation)).Lines.Should().ContainSingle("0.01 g is nothing to look for").Which.Quantity.Should().Be(0.15m);
    }

    [Test]
    public async Task A_rejected_requisition_put_right_in_MMS_is_still_the_one_the_app_filed()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var id = Guid.NewGuid();
        await FileAsync(bms, id, 1000m);
        var queries = On<IRequisitionQueries>(shop.Warehouse);
        var filed = await queries.GetAsync((await queries.ListAsync(Cancellation)).Single().Id, Cancellation);
        await On<IRequisitionEditor>(shop.Warehouse).RejectAsync(new RequisitionStep(filed.Id, filed.UpdatedAt, "Ask for less"), Cancellation);

        var rejected = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);
        var opened = await On<IRequisitionQueries>(shop.Office).GetAsync(filed.Id, Cancellation);
        await On<IRequisitionEditor>(shop.Office).SubmitAsync(new RequisitionSaveRequest(opened, opened.UpdatedAt), Cancellation);

        (rejected.Status, rejected.Reason).Should().Be((RequisitionStatus.Rejected, "Ask for less"));
        (await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition)).Status.Should().Be(RequisitionStatus.Submitted);
    }

    private sealed record Shop(Microsoft.Extensions.DependencyInjection.ServiceProvider Office, Microsoft.Extensions.DependencyInjection.ServiceProvider Warehouse, string AdministratorsToken, string Key);

    // An administrator in the office, the warehouse's person, flour linked to TinapayanRMS's in two lots, and TinapayanBMS's key.
    private async Task<Shop> ShopAsync()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("warehouse", rights: [Right(AccessArea.Requisitions, approve: true), Right(AccessArea.Releases, edit: true)]);
        var own = await SeedUserAsync("bms", rights: [Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Returns, edit: true)]);
        var office = NewPc();
        var warehouse = NewPc();
        var signedIn = await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        await On<ISignIn>(warehouse).SignInAsync(new SignInRequest("warehouse", TestPassword, "WAREHOUSE"), Cancellation);
        await On<IUnitOfMeasureEditor>(office).SaveAsync(new([new UnitOfMeasureDetail(0, "gram", "g")], [], []), Cancellation);
        var gram = (await On<IUnitOfMeasureEditor>(office).GetAllAsync(Cancellation)).Single().Id;
        await On<IDepartmentEditor>(office).SaveAsync(new([new DepartmentDetail(0, "Production", true)], [], []), Cancellation);
        var production = (await On<IDepartmentEditor>(office).GetAllAsync(Cancellation)).Single().Id;
        var mill = await On<ISupplierEditor>(office).SaveAsync(new SupplierSaveRequest(new SupplierDetail(0, "Mill", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await On<IItemEditor>(office).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Bread Flour", null, null, gram, null, null, null, null, null, null, null, null, null, string.Empty, true, null, null, true, null, null, []), null), Cancellation);
        await LinkToRmsAsync(flour);
        await ReceiveOnAnOrderAsync(On<IPurchaseOrderStockEditor>(office), new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, mill, null, null, null, null, null,
            [
                new ReceiptLineDetail(flour, gram, 5000m, "SOON", Today.AddDays(30), Location.WarehouseId, string.Empty, null, false, null),
                new ReceiptLineDetail(flour, gram, 20000m, "LATE", Today.AddDays(90), Location.WarehouseId, string.Empty, null, false, null),
            ]));
        var key = await On<IAppKeys>(office).CreateAsync(new AppKeyRequest("TinapayanBMS", own.Id, production), Cancellation);
        return new(office, warehouse, signedIn.Token, key);
    }

    // As Import from TinapayanRMS links it, with no TinapayanRMS here to import from.
    private async Task LinkToRmsAsync(int itemId)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Items.Where(i => i.Id == itemId).ExecuteUpdateAsync(set => set.SetProperty(i => i.RmsMaterialId, RmsFlour), Cancellation);
    }

    private static ProductionRequest Request(IReadOnlyList<ProductionLine> lines) => new(Today, Today.AddDays(1), "Ana Cruz", "For PS-2026-0001.", lines);

    private static async Task<ProductionRequisition> FileAsync(HttpClient bms, Guid id, decimal grams)
    {
        var answer = await PutAsync(bms, $"requisitions/{id}", Request([new(RmsFlour, "Bread Flour", "g", grams)]), ProductionWireJson.Default.ProductionRequest);
        answer.StatusCode.Should().Be(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync(Cancellation));
        return (await answer.Content.ReadFromJsonAsync(ProductionWireJson.Default.ProductionRequisition, Cancellation))!;
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient bms, Guid id) => bms.PostAsJsonAsync(
        new Uri($"/api/v1/production/requisitions/{id}/cancel", UriKind.Relative), new ProductionCancel("The schedule was revised"), ProductionWireJson.Default.ProductionCancel, Cancellation);

    private static async Task ApproveAsync(Shop shop, ProductionRequisition filed, decimal grams)
    {
        var queries = On<IRequisitionQueries>(shop.Warehouse);
        var opened = await queries.GetAsync((await queries.ListAsync(Cancellation)).Single(r => r.Number == filed.Number).Id, Cancellation);
        await On<IRequisitionEditor>(shop.Warehouse).ApproveAsync(new RequisitionApproval(opened.Id, opened.UpdatedAt, [new ApprovedLine(opened.Lines.Single().Id, grams)]), Cancellation);
    }

    private static async Task ReleaseAsync(Shop shop, int requisitionId)
    {
        var plan = await On<IReleaseQueries>(shop.Warehouse).GetPlanAsync(requisitionId, Cancellation);
        var line = plan.Lines.Single();
        await On<IReleaseEditor>(shop.Warehouse).PostAsync(new ReleaseRequest(
            requisitionId, plan.SavedAt, Today, "Ben Reyes", null, [.. line.Proposed.Select(p => new ReleasePick(line.RequisitionLineId, p.LotId, p.LocationId, p.Sublocation, p.Quantity))]), Cancellation);
    }

    private static Task<IReadOnlyList<ProductionStock>> StockAsync(HttpClient bms, DateOnly on) =>
        GetAsync(bms, $"stock?inDateOn={on:yyyy-MM-dd}", ProductionWireJson.Default.IReadOnlyListProductionStock);

    private static async Task<T> GetAsync<T>(HttpClient bms, string path, JsonTypeInfo<T> type) =>
        (await bms.GetFromJsonAsync(new Uri("/api/v1/production/" + path, UriKind.Relative), type, Cancellation))!;

    private static Task<HttpResponseMessage> PutAsync<T>(HttpClient bms, string path, T body, JsonTypeInfo<T> type) =>
        bms.PutAsJsonAsync(new Uri("/api/v1/production/" + path, UriKind.Relative), body, type, Cancellation);
}
