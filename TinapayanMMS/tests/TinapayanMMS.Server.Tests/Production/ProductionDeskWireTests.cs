using System.Net;
using System.Text.Json.Serialization.Metadata;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Production;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Tests.Production;

/// <summary>
/// TinapayanBMS at the warehouse's door (docs/adr/0038), over the wire as it calls: what its key opens and what it doesn't,
/// and the stock it's told of. Its requisitions and returns are retired (docs/adr/0050): their calls answer 404.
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
        var business = await BusinessAsync();
        using var bms = NewCaller(business.Key);
        using var stranger = NewCaller("mms-not-a-key");
        using var nobody = NewCaller(null);

        (await GetAsync(bms, "status", ProductionWireJson.Default.ProductionStatus)).Should().BeEquivalentTo(new { Name = "TinapayanMMS", Department = "Production" });
        SayTheServersVersion(bms);
        foreach (var path in new[] { "/api/v1/items", "/api/v1/requisitions", "/api/v1/releases/plan/1", "/api/v1/server/backups", "/api/v1/server/app-keys", "/api/v1/accounts/me" })
        {
            (await bms.GetAsync(new Uri(path, UriKind.Relative), Cancellation)).StatusCode.Should().BeOneOf([HttpStatusCode.Unauthorized, HttpStatusCode.NotFound], path);
        }

        foreach (var refused in new[] { stranger, nobody })
        {
            var answer = await refused.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation);
            answer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await answer.Content.ReadAsStringAsync(Cancellation)).Should().Contain("Connected Applications");
        }

        using var signedIn = NewCaller(null);
        signedIn.DefaultRequestHeaders.Add("Authorization", "Bearer " + business.AdministratorsToken);
        (await signedIn.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "production's calls are for a key");
    }

    [Test]
    public async Task A_removed_key_opens_nothing_and_neither_does_one_whose_user_is_no_longer_active()
    {
        var business = await BusinessAsync();
        using var bms = NewCaller(business.Key);
        var keys = On<IAppKeys>(business.Office);
        var listed = (await keys.ListAsync(Cancellation)).Single();
        (listed.Name, listed.User, listed.Department, listed.LastUsedAt).Should().Be(("TinapayanBMS", "bms (test)", "Production", null));
        await GetAsync(bms, "status", ProductionWireJson.Default.ProductionStatus);
        (await keys.ListAsync(Cancellation)).Single().LastUsedAt.Should().NotBeNull();

        var user = (await On<IUserEditor>(business.Office).ListAsync(Cancellation)).Single(u => u.UserName == "bms");
        await On<IUserEditor>(business.Office).SaveAsync(new UserSaveRequest(user.Id, user.UserName, user.FullName, false, false, user.Rights, null, user.UpdatedAt), Cancellation);
        (await bms.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        user = (await On<IUserEditor>(business.Office).ListAsync(Cancellation)).Single(u => u.UserName == "bms");
        await On<IUserEditor>(business.Office).SaveAsync(new UserSaveRequest(user.Id, user.UserName, user.FullName, false, true, user.Rights, null, user.UpdatedAt), Cancellation);
        await keys.RemoveAsync(listed.Id, Cancellation);
        (await bms.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task A_key_is_made_only_for_a_user_of_the_app_s_own_and_once_for_each_app()
    {
        var business = await BusinessAsync();
        var keys = On<IAppKeys>(business.Office);
        var people = await On<IUserEditor>(business.Office).ListAsync(Cancellation);
        var department = (await On<IDepartmentEditor>(business.Office).GetAllAsync(Cancellation)).Single().Id;

        var forAnAdministrator = () => keys.CreateAsync(new AppKeyRequest("Another", people.Single(u => u.IsAdministrator).Id, department), Cancellation);
        var again = () => keys.CreateAsync(new AppKeyRequest("tinapayanbms", people.Single(u => u.UserName == "bms").Id, department), Cancellation);

        await forAnAdministrator.Should().ThrowAsync<Exception>().WithMessage("*Add a user for the application alone*");
        await again.Should().ThrowAsync<Exception>().WithMessage("*has a key already*");
    }

    [Test]
    public async Task Stock_is_what_s_on_hand_whatever_the_day_asked_about_and_nothing_is_promised()
    {
        var business = await BusinessAsync();
        using var bms = NewCaller(business.Key);

        var today = (await StockAsync(bms, Today)).Single();
        var later = (await StockAsync(bms, Today.AddDays(40))).Single();

        today.Should().Be(new ProductionStock(RmsFlour, "Bread Flour", "g", 25000m, 0m));
        later.InStock.Should().Be(25000m, "nothing expires: the day TinapayanBMS sends no longer narrows the stock (docs/adr/0049)");
        await On<IMaterialTransferEditor>(business.Warehouse).SaveAsync(new MaterialTransferSaveRequest(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, Today, business.Production, Location.WarehouseId, null, null, 0, null, null,
            [new IssuedLineDetail(0, business.Flour, business.Gram, 6000m, Location.WarehouseId, "B2", Today)]), null), Cancellation);
        var asked = (await GetAsync(bms, $"stock?inDateOn={Today:yyyy-MM-dd}&besides={Guid.NewGuid()}", ProductionWireJson.Default.IReadOnlyListProductionStock)).Single();
        (asked.InStock, asked.Promised).Should().Be((25000m, 0m), "a draft transfer moves nothing and promises nothing: what goes leaves stock on Transfer (docs/adr/0050)");
    }

    [Test]
    public async Task The_retired_requisition_and_return_calls_answer_not_found()
    {
        var business = await BusinessAsync();
        using var bms = NewCaller(business.Key);
        var id = Guid.NewGuid();

        var answers = new[]
        {
            await bms.PutAsync(new Uri($"/api/v1/production/requisitions/{id}", UriKind.Relative), Json(), Cancellation),
            await bms.GetAsync(new Uri($"/api/v1/production/requisitions/{id}", UriKind.Relative), Cancellation),
            await bms.PostAsync(new Uri($"/api/v1/production/requisitions/{id}/cancel", UriKind.Relative), Json(), Cancellation),
            await bms.PutAsync(new Uri($"/api/v1/production/returns/{id}", UriKind.Relative), Json(), Cancellation),
        };

        answers.Select(a => a.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.NotFound, "the warehouse types the department's slip in as a material transfer (docs/adr/0050)");
    }

    private sealed record Business(
        Microsoft.Extensions.DependencyInjection.ServiceProvider Office, Microsoft.Extensions.DependencyInjection.ServiceProvider Warehouse, string AdministratorsToken, string Key,
        int BmsUserId, int Production, int Flour, int Gram);

    // An administrator in the office, the warehouse's person, flour linked to TinapayanRMS's on two shelves, and TinapayanBMS's key.
    private async Task<Business> BusinessAsync()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("warehouse", rights: [Right(AccessArea.MaterialTransfers, edit: true)]);
        var own = await SeedUserAsync("bms");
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
            0, "Bread Flour", null, null, gram, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        await LinkToRmsAsync(flour);
        await ReceiveOnAnOrderAsync(On<IPurchaseOrderStockEditor>(office), mill, Today, Came(flour, gram, 5000m, Location.WarehouseId, string.Empty, null),
                Came(flour, gram, 20000m, Location.WarehouseId, "B2", null));
        var key = await On<IAppKeys>(office).CreateAsync(new AppKeyRequest("TinapayanBMS", own.Id, production), Cancellation);
        return new(office, warehouse, signedIn.Token, key, own.Id, production, flour, gram);
    }

    // As Import from TinapayanRMS links it, with no TinapayanRMS here to import from.
    private async Task LinkToRmsAsync(int itemId)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Items.Where(i => i.Id == itemId).ExecuteUpdateAsync(set => set.SetProperty(i => i.RmsMaterialId, RmsFlour), Cancellation);
    }

    private static StringContent Json() => new("{}", System.Text.Encoding.UTF8, "application/json");

    private static Task<IReadOnlyList<ProductionStock>> StockAsync(HttpClient bms, DateOnly on) =>
        GetAsync(bms, $"stock?inDateOn={on:yyyy-MM-dd}", ProductionWireJson.Default.IReadOnlyListProductionStock);

    private static async Task<T> GetAsync<T>(HttpClient bms, string path, JsonTypeInfo<T> type) =>
        (await bms.GetFromJsonAsync(new Uri("/api/v1/production/" + path, UriKind.Relative), type, Cancellation))!;
}
