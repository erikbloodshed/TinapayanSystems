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
/// the stock it's told of, a new requisition refused (docs/adr/0041), and one it filed before released by the warehouse's
/// own people, told back and partly sent back.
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
        var id = Guid.NewGuid();
        await FiledBeforeAsync(shop, id, 6000m, RequisitionStatus.PartlyReleased, released: 1000m);
        (await StockAsync(bms, Today)).Single().Promised.Should().Be(5000m, "what's still to go of one partly released before");
        (await GetAsync(bms, $"stock?inDateOn={Today:yyyy-MM-dd}&besides={id}", ProductionWireJson.Default.IReadOnlyListProductionStock)).Single().Promised.Should().Be(0m, "that's set aside for the one who asks");
    }

    [Test]
    public async Task A_new_requisition_is_refused_and_one_filed_before_is_released_told_back_and_what_never_came_sent_back_as_a_draft()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var id = Guid.NewGuid();
        var listed = await FiledBeforeAsync(shop, id, 8000m, RequisitionStatus.Submitted);

        var refused = await PutAsync(bms, $"requisitions/{Guid.NewGuid()}", Request([new(RmsFlour, "Bread Flour", "g", 1000m)]), ProductionWireJson.Default.ProductionRequest);
        var again = await FileAsync(bms, id, 8000m);

        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await refused.Content.ReadFromJsonAsync(WireJson.Default.ApiError, Cancellation))!.Error.Should().Contain("paper slip");
        (again.Number, again.Status).Should().Be(("MRS-2026-0001", RequisitionStatus.Draft), "one filed before is answered as it is, and it waits for no approval");
        (await On<IRequisitionQueries>(shop.Office).ListAsync(Cancellation)).Should().ContainSingle();

        await ReleaseAsync(shop, listed);
        var released = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);

        released.Status.Should().Be(RequisitionStatus.Released);
        released.Lines.Single().Should().Be(new ProductionRequisitionLine(RmsFlour, "Bread Flour", "g", 8000m, 8000m, 8000m));
        released.Released.Select(l => (l.ReleaseNumber, l.RmsMaterialId, l.LotNumber, l.ExpiryDate, l.Quantity)).Should().Equal(
            ("MIS-2026-0001", RmsFlour, "SOON", Today.AddDays(30), 5000m), ("MIS-2026-0001", RmsFlour, "LATE", Today.AddDays(90), 3000m));

        var back = new ProductionReturn(id, Today, "Ben Reyes", [new ProductionReturnLine(released.Released[1].ReleaseLineId, 150m)]);
        var returnId = Guid.NewGuid();
        (await PutAsync(bms, $"returns/{returnId}", back, ProductionWireJson.Default.ProductionReturn)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PutAsync(bms, $"returns/{returnId}", back, ProductionWireJson.Default.ProductionReturn)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var draft = (await On<IStoresReturnQueries>(shop.Office).ListAsync(Cancellation)).Should().ContainSingle().Subject;
        (draft.Status, draft.Number, draft.Department).Should().Be((ReceiptStatus.Draft, null, "Production"));
        (await StockAsync(bms, Today)).Single().InStock.Should().Be(17000m, "a draft puts nothing back until the warehouse posts it");
        (await On<IStoresReturnQueries>(shop.Office).GetAsync(draft.Id, Cancellation)).Remarks.Should().Contain("MRS-2026-0001").And.Contain("Ben Reyes");
    }

    [Test]
    public async Task A_requisition_filed_before_is_cancelled_or_closed_short_once_something_is_released_against_it()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var (dropped, taken) = (Guid.NewGuid(), Guid.NewGuid());
        await FiledBeforeAsync(shop, dropped, 1000m, RequisitionStatus.Approved);
        await FiledBeforeAsync(shop, taken, 30000m, RequisitionStatus.PartlyReleased, released: 25000m);

        var cancelled = await CancelAsync(bms, dropped);
        var again = await CancelAsync(bms, dropped);
        var begun = await CancelAsync(bms, taken);

        (cancelled.StatusCode, again.StatusCode).Should().Be((HttpStatusCode.OK, HttpStatusCode.OK));
        var gone = (await cancelled.Content.ReadFromJsonAsync(ProductionWireJson.Default.ProductionRequisition, Cancellation))!;
        (gone.Status, gone.Reason).Should().Be((RequisitionStatus.Cancelled, "The schedule was revised"));
        var closed = (await begun.Content.ReadFromJsonAsync(ProductionWireJson.Default.ProductionRequisition, Cancellation))!;
        (closed.Status, closed.Lines.Single().Released).Should().Be((RequisitionStatus.ClosedShort, 25000m));
    }

    [Test]
    public async Task An_item_kept_in_kilograms_as_the_import_makes_it_is_told_in_grams()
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
        var inMms = await FiledBeforeAsync(shop, id, 7.0676m, RequisitionStatus.Submitted, unitId: kilogram);
        await ReleaseAsync(shop, inMms);
        var released = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);
        var back = new ProductionReturn(id, Today, "Ben Reyes", [new ProductionReturnLine(released.Released[1].ReleaseLineId, 150m), new ProductionReturnLine(released.Released[0].ReleaseLineId, 0.01m)]);
        (await PutAsync(bms, $"returns/{Guid.NewGuid()}", back, ProductionWireJson.Default.ProductionReturn)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        released.Lines.Single().Should().Be(new ProductionRequisitionLine(RmsFlour, "Bread Flour", "g", 7067.6m, 7067.6m, 7067.6m));
        released.Released.Select(l => l.Quantity).Should().Equal(5000m, 2067.6m);
        var draft = (await On<IStoresReturnQueries>(shop.Office).ListAsync(Cancellation)).Single();
        (await On<IStoresReturnQueries>(shop.Office).GetAsync(draft.Id, Cancellation)).Lines.Should().ContainSingle("0.01 g is nothing to look for").Which.Quantity.Should().Be(0.15m);
    }

    [Test]
    public async Task What_s_missing_is_refused_once_the_item_is_kept_in_a_unit_told_otherwise_and_taken_in_one_told_alike()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        await On<IUnitOfMeasureEditor>(shop.Office).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "hectogram", "hg")], [], []), Cancellation);
        var units = (await On<IUnitOfMeasureEditor>(shop.Office).GetAllAsync(Cancellation)).ToDictionary(u => u.Abbreviation, u => u.Id);
        var id = Guid.NewGuid();
        await ReleaseAsync(shop, await FiledBeforeAsync(shop, id, 8000m, RequisitionStatus.Submitted));
        var released = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);
        var back = new ProductionReturn(id, Today, "Ben Reyes", [new ProductionReturnLine(released.Released[1].ReleaseLineId, 150m)]);

        await ChangeUnitAsync(shop, units["hg"], 0.01m);
        var refused = await PutAsync(bms, $"returns/{Guid.NewGuid()}", back, ProductionWireJson.Default.ProductionReturn);
        await ChangeUnitAsync(shop, units["kg"], 0.1m);
        var taken = await PutAsync(bms, $"returns/{Guid.NewGuid()}", back, ProductionWireJson.Default.ProductionReturn);

        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "counted in g, it would be taken as 150 hg");
        (await refused.Content.ReadFromJsonAsync(WireJson.Default.ApiError, Cancellation))!.Error.Should().StartWith("Bread Flour's standard unit changed in MMS after MIS-2026-0001");
        taken.StatusCode.Should().Be(HttpStatusCode.NoContent, "kept in kg, as it was in g, it's told in g");
        var draft = (await On<IStoresReturnQueries>(shop.Office).ListAsync(Cancellation)).Single();
        (await On<IStoresReturnQueries>(shop.Office).GetAsync(draft.Id, Cancellation)).Lines.Single().Quantity.Should().Be(0.15m);
        (await StockAsync(bms, Today)).Single().InStock.Should().Be(17000m, "told in g still, through both changes");
    }

    [Test]
    public async Task What_s_missing_is_refused_once_the_item_is_back_in_its_unit_at_another_scale()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        await On<IUnitOfMeasureEditor>(shop.Office).SaveAsync(new([new UnitOfMeasureDetail(0, "box", "bx")], [], []), Cancellation);
        var units = (await On<IUnitOfMeasureEditor>(shop.Office).GetAllAsync(Cancellation)).ToDictionary(u => u.Abbreviation, u => u.Id);
        var id = Guid.NewGuid();
        await ReleaseAsync(shop, await FiledBeforeAsync(shop, id, 8000m, RequisitionStatus.Submitted));
        var released = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);
        var back = new ProductionReturn(id, Today, "Ben Reyes", [new ProductionReturnLine(released.Released[1].ReleaseLineId, 150m)]);

        await ChangeUnitAsync(shop, units["bx"], 0.1m);
        await ChangeUnitAsync(shop, units["g"], 12m);
        var refused = await PutAsync(bms, $"returns/{Guid.NewGuid()}", back, ProductionWireJson.Default.ProductionReturn);

        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "in g again, but its records are 1.2 times what production was told");
        (await refused.Content.ReadFromJsonAsync(WireJson.Default.ApiError, Cancellation))!.Error.Should().StartWith("Bread Flour's standard unit changed in MMS after MIS-2026-0001");
    }

    // The item's standard unit changed on the Items screen, its records converted: how many of the new one of its own is.
    private static async Task ChangeUnitAsync(Shop shop, int unit, decimal perOld)
    {
        var flour = await On<IItemQueries>(shop.Office).GetAsync(shop.Flour, Cancellation);
        await On<IItemEditor>(shop.Office).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = unit }, flour.UpdatedAt, new UnitConversionAnswer(flour.StandardUnitId, perOld)), Cancellation);
    }

    [Test]
    public async Task A_requisition_rejected_before_is_told_as_a_draft_waiting_to_be_released()
    {
        var shop = await ShopAsync();
        using var bms = NewCaller(shop.Key);
        var id = Guid.NewGuid();
        await FiledBeforeAsync(shop, id, 1000m, RequisitionStatus.Rejected, reason: "Ask for less");

        var told = await GetAsync(bms, $"requisitions/{id}", ProductionWireJson.Default.ProductionRequisition);

        (told.Status, told.Reason).Should().Be((RequisitionStatus.Draft, "Ask for less"));
    }

    private sealed record Shop(
        Microsoft.Extensions.DependencyInjection.ServiceProvider Office, Microsoft.Extensions.DependencyInjection.ServiceProvider Warehouse, string AdministratorsToken, string Key,
        int BmsUserId, int Production, int Flour, int Gram);

    // An administrator in the office, the warehouse's person, flour linked to TinapayanRMS's in two lots, and TinapayanBMS's key.
    private async Task<Shop> ShopAsync()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("warehouse", rights: [Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Releases, edit: true)]);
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
        return new(office, warehouse, signedIn.Token, key, own.Id, production, flour, gram);
    }

    // A requisition the app filed before MMS took them on paper alone (docs/adr/0041), at the step it was left at; its id.
    private async Task<int> FiledBeforeAsync(
        Shop shop, Guid sourceId, decimal quantity, RequisitionStatus status, decimal released = 0m, int? unitId = null, string? reason = null)
    {
        await using var dbContext = CreateDbContext();
        var factor = unitId is null ? 1m : 1000m;
        var requisition = new Requisition
        {
            Number = $"MRS-2026-{await dbContext.Requisitions.CountAsync(Cancellation) + 1:D4}", SourceId = sourceId, Status = status, RequestedOn = Today, NeededOn = Today,
            DepartmentId = shop.Production, IssueFromLocationId = Location.WarehouseId, Remarks = "Asked for by Ana Cruz in TinapayanBMS.", CreatedByUserId = shop.BmsUserId,
            Reason = reason, UpdatedAt = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified),
            Lines =
            [
                new RequisitionLine
                {
                    SortOrder = 1, ItemId = shop.Flour, UnitId = unitId ?? shop.Gram, UomFactor = 1m, Quantity = quantity, StandardQuantity = quantity,
                    ReleasedStandardQuantity = released / factor,
                },
            ],
        };
        dbContext.Requisitions.Add(requisition);
        await dbContext.SaveChangesAsync(Cancellation);
        return requisition.Id;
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
