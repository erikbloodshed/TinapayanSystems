using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Rms;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Server.Tests.Items;

/// <summary>The items' use cases and Settings → TinapayanRMS over the wire: each method's round trip.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task An_item_goes_over_the_wire_with_its_choices_and_catalog()
    {
        using var pc = await SignedInPcAsync("keeper", isAdministrator: false);
        await On<IUnitOfMeasureEditor>(pc).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await On<ICategoryEditor>(pc).SaveAsync(new([new CategoryDetail(0, "Flour", "FLR-##")], [], []), Cancellation);
        var mills = await On<ISupplierEditor>(pc).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var choices = await On<IItemQueries>(pc).GetChoicesAsync(Cancellation);
        var (kg, sack, category) = (choices.Units.Single(u => u.Abbreviation == "kg").Id, choices.Units.Single(u => u.Abbreviation == "sk").Id, choices.Categories.Single().Id);

        (await On<IItemQueries>(pc).NextCodeAsync(category, Cancellation)).Text.Should().Be("FLR-01");
        var item = new ItemDetail(0, "", "Flour", "Bread flour", category, kg, sack, 25m, null, null, 80m, 100m, mills, null, choices.Locations.Single().Id, "A1", true, 180, null, true, null, null,
            [new CatalogEntry(mills, "MC-1", null, null, 1250.5m, 2)]);
        var id = await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(item, null), Cancellation);

        var saved = await On<IItemQueries>(pc).GetAsync(id, Cancellation);
        saved.Should().BeEquivalentTo(item with { Id = id, Code = "FLR-01" }, o => o.Excluding(i => i.UpdatedAt));
        (await On<IItemQueries>(pc).ListAsync(Cancellation)).Single().Code.Should().Be("FLR-01");
        (await On<IItemQueries>(pc).GetCatalogAsync(mills, Cancellation)).Single().LastPrice.Should().Be(1250.5m);

        await On<IItemEditor>(pc).RenameAsync(new ItemRename(id, "Bread Flour", []), Cancellation);
        await On<IItemEditor>(pc).MoveAsync(new ItemMoves([new ItemMove(id, null)], []), Cancellation);
        (await On<IItemQueries>(pc).ListAsync(Cancellation)).Single().Should().Match<ItemSummary>(i => i.Name == "Bread Flour" && i.CategoryId == null);
    }

    [Test]
    public async Task Rms_settings_keep_the_key_out_of_sight_and_an_unreachable_rms_is_said_in_words()
    {
        using var pc = await SignedInPcAsync("admin", isAdministrator: true);
        var rms = On<IRmsSettingsEditor>(pc);

        await rms.SaveAsync(new RmsSettingsSave("http://127.0.0.1:9", "secret"), Cancellation);
        await rms.SaveAsync(new RmsSettingsSave("http://127.0.0.1:9", null), Cancellation);
        var testing = () => rms.TestAsync(Cancellation);

        (await rms.GetAsync(Cancellation)).Should().Be(new RmsSettingsDetail("http://127.0.0.1:9", true));
        await testing.Should().ThrowAsync<BusinessRuleException>().WithMessage("Couldn't reach TinapayanRMS at http://127.0.0.1:9.*");
    }

    private async Task<ServiceProvider> SignedInPcAsync(string userName, bool isAdministrator)
    {
        await SeedUserAsync(userName, isAdministrator, rights: [Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items, edit: true)]);
        var pc = NewPc();
        await On<ISignIn>(pc).SignInAsync(new SignInRequest(userName, TestPassword, "PC"), Cancellation);
        return pc;
    }
}
