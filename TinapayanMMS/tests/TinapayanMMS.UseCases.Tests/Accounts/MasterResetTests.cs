using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Accounts;

/// <summary>IMasterReset: everything back as on the day MMS was installed, but the administrator who asks (docs/adr/0028).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MasterResetTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_master_reset_empties_every_table_but_the_administrators_account_and_puts_the_Warehouse_back()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("ben", rights: Right(AccessArea.Items));
        await SeedDepartmentAsync("Production");
        using var services = UseCasesAs(admin);
        using var anyone = UseCasesAs(null);
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(services);
        await transfer.ImportAsync(new(DataKind.Suppliers, "Name\r\nMills Co\r\n"), Cancellation);
        await transfer.ImportAsync(new(DataKind.Items, "Code,Name,Standard Unit,Purchasing Unit,Purchasing Factor,Tracks Expiry\r\nF1,Flour,kg,sk,25,Yes\r\n"), Cancellation);
        await transfer.ImportAsync(new(DataKind.Catalog, "Supplier,Code,Supplier's Code,Pack Unit,Pack Factor,Last Price\r\nMills Co,F1,MF-25,sk,25,1250\r\n"), Cancellation);
        (await transfer.ImportAsync(new(DataKind.Stock, "Code,Lot,Expiry,Location,Sublocation,Quantity,Unit\r\nF1,L1,2027-03-01,Warehouse,A1,3,sk\r\n"), Cancellation))
            .Problems.Should().BeEmpty();
        await UseCase<ISignIn>(anyone).SignInAsync(new SignInRequest("ben", TestPassword, "LINE-PC"), Cancellation);
        await using (var dbContext = CreateDbContext())
        {
            var chiller = new Location { Name = "Chiller", Address = string.Empty, IsActive = true };
            dbContext.Locations.Add(chiller);
            dbContext.StoresSettings.Add(new StoresSettings { NearExpiryDays = 7 });
            dbContext.TaxingSchemes.Add(new TaxingScheme { Name = "VAT 5%", TaxName = "VAT", Rate = 5m });
            await dbContext.TaxingSchemes.Where(t => t.Id == TaxingScheme.VatId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Rate, 10m), Cancellation);
            dbContext.SecuritySettings.Add(new SecuritySettings { SessionHours = 2, AutoLockMinutes = 3 });
            await dbContext.SaveChangesAsync(Cancellation);
            await dbContext.Users.Where(u => u.Id == admin.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DefaultLocationId, chiller.Id), Cancellation);
        }

        var before = await RowsAsync();
        var file = await UseCase<IMasterReset>(services).ResetAsync(new MasterResetRequest(TestPassword, " RESET "), Cancellation);
        var after = await RowsAsync();

        before.Keys.Should().Contain(["items", "suppliers", "supplier_items", "stock_levels", "stock_lots", "stock_movements", "form_series",
            "departments", "units_of_measure", "sublocations", "stores_settings", "security_settings", "user_sessions", "user_access_rights", "taxing_schemes"],
            "the test fills the tables a reset empties");
        file.Should().Be("BeforeStartOver.backup");
        after.Should().BeEquivalentTo(new Dictionary<string, int> { ["users"] = 1, ["locations"] = 1, ["taxing_schemes"] = 2 });
        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.Users.SingleAsync(Cancellation)).Should().BeEquivalentTo(new { admin.Id, IsAdministrator = true, DefaultLocationId = (int?)null });
            (await dbContext.Locations.SingleAsync(Cancellation)).Should().BeEquivalentTo(new { Id = Location.WarehouseId, Name = "Warehouse", IsDefault = true, IsActive = true });
            (await dbContext.TaxingSchemes.OrderBy(t => t.Id).Select(t => new { t.Id, t.Name, t.Rate }).ToListAsync(Cancellation))
                .Should().BeEquivalentTo([new { Id = TaxingScheme.VatId, Name = "VAT", Rate = 12m }, new { Id = TaxingScheme.NoTaxId, Name = "No Tax", Rate = 0m }], "they're put back as a new database has them");
        }

        services.GetRequiredService<RecordedChanges>().Published.Select(c => c.Area).Should().Contain(Enum.GetValues<ChangeArea>(), "every open screen reads again");
        (await UseCase<ISignIn>(anyone).SignInAsync(new SignInRequest("admin", TestPassword, "PC"), Cancellation)).User.Id.Should().Be(admin.Id);
        var ben = () => UseCase<ISignIn>(anyone).SignInAsync(new SignInRequest("ben", TestPassword, "PC"), Cancellation);
        await ben.Should().ThrowAsync<BusinessRuleException>("every other user is gone");
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await transfer.ImportAsync(new(DataKind.Items, "Code,Name,Standard Unit\r\nF1,Flour,kg\r\n"), Cancellation);
        (await transfer.ImportAsync(new(DataKind.Stock, "Code,Lot,Location,Quantity,Unit\r\nF1,L1,Warehouse,3,kg\r\n"), Cancellation)).FormNumber
            .Should().EndWith("-0001", "form numbers start again");
    }

    [Test]
    public async Task A_master_reset_is_refused_without_RESET_typed_the_administrators_password_or_an_administrator()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        var ben = await SeedUserAsync("ben", rights: Right(AccessArea.Items, edit: true));
        await SeedDepartmentAsync("Production");
        using var services = UseCasesAs(admin);
        using var bens = UseCasesAs(ben);
        var reset = UseCase<IMasterReset>(services);

        var unsaid = () => reset.ResetAsync(new MasterResetRequest(TestPassword, "reset"), Cancellation);
        var wrong = () => reset.ResetAsync(new MasterResetRequest("not it at all", "RESET"), Cancellation);
        var notAdministrator = () => UseCase<IMasterReset>(bens).ResetAsync(new MasterResetRequest(TestPassword, "RESET"), Cancellation);

        await unsaid.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type RESET, in capitals, to say you mean to reset everything.");
        await wrong.Should().ThrowAsync<BusinessRuleException>().WithMessage("Your password isn't right.");
        await notAdministrator.Should().ThrowAsync<NoRightException>();
        (await RowsAsync()).Should().Contain(new KeyValuePair<string, int>("departments", 1)).And.Contain(new KeyValuePair<string, int>("users", 2));
        services.GetRequiredService<RecordedChanges>().Published.Should().BeEmpty();
    }

    // Every table of the model that has rows, with how many.
    private async Task<Dictionary<string, int>> RowsAsync()
    {
        await using var dbContext = CreateDbContext();
        var rows = new Dictionary<string, int>();
        foreach (var table in dbContext.Model.GetEntityTypes().Select(t => t.GetTableName()).OfType<string>().Distinct())
        {
            var sql = $"SELECT COUNT(*)::int AS \"Value\" FROM \"{table}\"";
            var count = await dbContext.Database.SqlQueryRaw<int>(sql).SingleAsync(Cancellation);
            if (count > 0)
            {
                rows[table] = count;
            }
        }

        return rows;
    }
}
