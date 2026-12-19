using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Settings;

/// <summary>Settings' tables: units, categories, locations, departments and Stores, read by anyone and saved with Settings' Edit.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReferenceEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_tables_changes_are_saved_together_and_published()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var units = UseCase<IUnitOfMeasureEditor>(services);
        await units.SaveAsync(Changes(added: [new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")]), Cancellation);
        var stored = await units.GetAllAsync(Cancellation);
        var sack = stored.Single(u => u.Name == "sack");

        await units.SaveAsync(
            Changes(added: [new UnitOfMeasureDetail(0, " gram ", " g ")], updated: [sack with { Abbreviation = "sck" }], deleted: [stored.Single(u => u.Name == "kilogram").Id]),
            Cancellation);

        (await units.GetAllAsync(Cancellation)).Select(u => (u.Name, u.Abbreviation)).Should().Equal(("gram", "g"), ("sack", "sck"));
        services.GetRequiredService<RecordedChanges>().Published.Should().Equal((ChangeArea.UnitsOfMeasure, 0L), (ChangeArea.UnitsOfMeasure, 0L));
    }

    [Test]
    public async Task A_unit_named_or_abbreviated_as_another_is_refused_whatever_its_capitals()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var units = UseCase<IUnitOfMeasureEditor>(services);
        await units.SaveAsync(Changes(added: [new UnitOfMeasureDetail(0, "kilogram", "kg")]), Cancellation);

        var naming = () => units.SaveAsync(Changes(added: [new UnitOfMeasureDetail(0, "Kilogram", "kilo")]), Cancellation);
        var abbreviating = () => units.SaveAsync(Changes(added: [new UnitOfMeasureDetail(0, "kilo", "KG")]), Cancellation);

        await naming.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a unit named 'Kilogram'.*");
        await abbreviating.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a unit abbreviated 'KG'.*");
    }

    [Test]
    public async Task Saving_a_table_needs_settings_edit_right_but_reading_it_doesnt()
    {
        using var services = UseCasesAs(await SeedUserAsync("clerk"));
        var units = UseCase<IUnitOfMeasureEditor>(services);

        var saving = () => units.SaveAsync(Changes(added: [new UnitOfMeasureDetail(0, "kilogram", "kg")]), Cancellation);

        await saving.Should().ThrowAsync<NoRightException>();
        (await units.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_categorys_name_is_checked_and_kept_trimmed()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var categories = UseCase<ICategoryEditor>(services);

        var bad = () => categories.SaveAsync(Changes(added: [new CategoryDetail(0, "   ")]), Cancellation);
        await bad.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type the category's name.");
        await categories.SaveAsync(Changes(added: [new CategoryDetail(0, " Flour "), new CategoryDetail(0, "Dairy")]), Cancellation);

        (await categories.GetAllAsync(Cancellation)).Select(c => c.Name).Should().Equal("Dairy", "Flour");
    }

    [Test]
    public async Task A_location_keeps_its_sublocations_and_one_nothing_uses_is_deleted_with_them()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var locations = UseCase<ILocationEditor>(services);
        var warehouse = (await locations.GetAllAsync(Cancellation)).Single();

        await locations.SaveAsync(
            Changes(added: [new LocationDetail(0, "Chiller", true, ["B2", " b2 ", "B1"], " 12 Rizal St ")], updated: [warehouse with { Sublocations = ["A1", "A2"] }]),
            Cancellation);
        var stored = await locations.GetAllAsync(Cancellation);
        await locations.SaveAsync(Changes<LocationDetail>(deleted: [stored.Single(l => l.Name == "Chiller").Id]), Cancellation);

        warehouse.IsDefault.Should().BeTrue("the Warehouse is seeded as the shop's default");
        stored.Select(l => (l.Name, string.Join(",", l.Sublocations), l.Address)).Should().Equal(("Chiller", "B2,B1", "12 Rizal St"), ("Warehouse", "A1,A2", ""));
        (await locations.GetAllAsync(Cancellation)).Select(l => l.Name).Should().Equal("Warehouse");
        await using var dbContext = CreateDbContext();
        dbContext.Set<Sublocation>().Select(s => s.Name).Should().BeEquivalentTo(["A1", "A2"]);
    }

    [Test]
    public async Task One_active_location_is_the_default_and_it_moves_by_ticking_another()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var locations = UseCase<ILocationEditor>(services);
        await locations.SaveAsync(Changes(added: [new LocationDetail(0, "Chiller", true, [])]), Cancellation);
        var stored = await locations.GetAllAsync(Cancellation);
        var (chiller, warehouse) = (stored.Single(l => l.Name == "Chiller"), stored.Single(l => l.Name == "Warehouse"));

        var deletingTheDefault = () => locations.SaveAsync(Changes<LocationDetail>(deleted: [warehouse.Id]), Cancellation);
        var twoDefaults = () => locations.SaveAsync(Changes(updated: [chiller with { IsDefault = true }]), Cancellation);
        var anInactiveDefault = () => locations.SaveAsync(Changes(updated: [warehouse with { IsActive = false }]), Cancellation);
        await deletingTheDefault.Should().ThrowAsync<BusinessRuleException>().WithMessage(LocationEditor.OneDefaultText);
        await twoDefaults.Should().ThrowAsync<BusinessRuleException>().WithMessage(LocationEditor.OneDefaultText);
        await anInactiveDefault.Should().ThrowAsync<BusinessRuleException>().WithMessage(LocationEditor.InactiveDefaultText);

        await locations.SaveAsync(Changes(updated: [warehouse with { IsDefault = false }, chiller with { IsDefault = true }]), Cancellation);
        await locations.SaveAsync(Changes<LocationDetail>(deleted: [warehouse.Id]), Cancellation);

        (await locations.GetAllAsync(Cancellation)).Should().ContainSingle().Which.Should().Match<LocationDetail>(l => l.Name == "Chiller" && l.IsDefault);
    }

    [Test]
    public async Task A_location_in_use_isnt_deleted_but_one_only_a_users_default_is()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var locations = UseCase<ILocationEditor>(services);
        await locations.SaveAsync(Changes(added: [new LocationDetail(0, "Chiller", true, [])]), Cancellation);
        var chiller = (await locations.GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        await using (var dbContext = CreateDbContext())
        {
            var kg = new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" };
            dbContext.UnitsOfMeasure.Add(kg);
            await dbContext.SaveChangesAsync(Cancellation);
            dbContext.Items.Add(new Item { Name = "Butter", StandardUnitId = kg.Id, DefaultLocationId = chiller });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var ben = await SeedUserAsync("ben");
        await locations.SaveAsync(Changes(added: [new LocationDetail(0, "Freezer", true, [])]), Cancellation);
        var freezer = (await locations.GetAllAsync(Cancellation)).Single(l => l.Name == "Freezer").Id;
        using (var bens = UseCasesAs(ben))
        {
            await UseCase<TinapayanMMS.UseCases.Accounts.IMyAccount>(bens).SetDefaultLocationAsync(new(freezer), Cancellation);
        }

        var deletingTheChiller = () => locations.SaveAsync(Changes<LocationDetail>(deleted: [chiller]), Cancellation);
        await deletingTheChiller.Should().ThrowAsync<BusinessRuleException>().WithMessage(LocationEditor.InUseText("Chiller"));
        await locations.SaveAsync(Changes<LocationDetail>(deleted: [freezer]), Cancellation);

        (await locations.GetAllAsync(Cancellation)).Select(l => l.Name).Should().Equal("Chiller", "Warehouse");
        await using var check = CreateDbContext();
        check.Users.Single(u => u.Id == ben.Id).DefaultLocationId.Should().BeNull("a user's default goes with its location");
    }

    [Test]
    public async Task A_department_is_named_once_whatever_its_capitals_and_kept_trimmed()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var departments = UseCase<IDepartmentEditor>(services);
        await departments.SaveAsync(Changes(added: [new DepartmentDetail(0, " Production ", true), new DepartmentDetail(0, "Kitchen", false)]), Cancellation);

        var naming = () => departments.SaveAsync(Changes(added: [new DepartmentDetail(0, "PRODUCTION", true)]), Cancellation);
        var blank = () => departments.SaveAsync(Changes(added: [new DepartmentDetail(0, " ", true)]), Cancellation);

        await naming.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a department named 'PRODUCTION'.*");
        await blank.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type the department's name.");
        (await departments.GetAllAsync(Cancellation)).Select(d => (d.Name, d.IsActive)).Should().Equal(("Kitchen", false), ("Production", true));
        services.GetRequiredService<RecordedChanges>().Published.Should().Equal((ChangeArea.Departments, 0L));
    }

    [Test]
    public async Task Stores_near_expiry_days_are_kept_within_a_year()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var stores = UseCase<IStoresSettingsEditor>(services);
        var defaults = await stores.GetAsync(Cancellation);

        await stores.SaveAsync(new StoresSettingsDetail(14, ReceivingFields.All, AllowsNegativeStock: false), Cancellation);
        var tooLong = () => stores.SaveAsync(new StoresSettingsDetail(400, ReceivingFields.All, AllowsNegativeStock: false), Cancellation);

        defaults.NearExpiryDays.Should().Be(30);
        (await stores.GetAsync(Cancellation)).NearExpiryDays.Should().Be(14);
        await tooLong.Should().ThrowAsync<BusinessRuleException>().WithMessage("Near expiry is from 0 to 365 days.");
    }

    [Test]
    public async Task Negative_stock_is_off_until_it_is_turned_on_and_purchasing_hears_of_it()
    {
        using var services = UseCasesAs(await SeedUserAsync(
            "keeper", rights: [Right(AccessArea.Settings, edit: true), Right(AccessArea.PurchaseOrders, edit: false)]));
        var stores = UseCase<IStoresSettingsEditor>(services);
        var defaults = await stores.GetAsync(Cancellation);

        await stores.SaveAsync(defaults with { AllowsNegativeStock = true }, Cancellation);

        defaults.AllowsNegativeStock.Should().BeFalse("a new shop refuses a place below 0 (docs/adr/0022)");
        (await stores.GetAsync(Cancellation)).AllowsNegativeStock.Should().BeTrue();
        (await UseCase<IPurchaseOrderQueries>(services).GetChoicesAsync(Cancellation)).AllowsNegativeStock.Should().BeTrue(
            "the Return tab warns instead of leaving the server to refuse it");
    }

    [Test]
    public async Task Receiving_asks_for_every_field_until_some_are_turned_off_and_purchasing_hears_of_it()
    {
        using var services = UseCasesAs(await SeedUserAsync(
            "keeper", rights: [Right(AccessArea.Settings, edit: true), Right(AccessArea.PurchaseOrders, edit: false)]));
        var stores = UseCase<IStoresSettingsEditor>(services);
        var defaults = await stores.GetAsync(Cancellation);

        await stores.SaveAsync(new StoresSettingsDetail(30, new ReceivingFields(Lot: false, Expiry: true, Sublocation: false, Temperature: false), AllowsNegativeStock: false), Cancellation);

        defaults.Receiving.Should().Be(ReceivingFields.All);
        (await stores.GetAsync(Cancellation)).Receiving.Should().Be(new ReceivingFields(false, true, false, false));
        var choices = await UseCase<IPurchaseOrderQueries>(services).GetChoicesAsync(Cancellation);
        choices.Receiving.Should().Be(new ReceivingFields(false, true, false, false));
        services.GetRequiredService<RecordedChanges>().Published.Should().Equal((ChangeArea.StoresSettings, (long)StoresSettings.SingletonId));
    }

    [Test]
    public async Task A_taxing_scheme_is_named_once_its_rate_is_within_100_percent_and_one_a_supplier_names_isnt_deleted()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true)]));
        var schemes = UseCase<ITaxingSchemeEditor>(services);
        var seeded = await schemes.GetAllAsync(Cancellation);
        await schemes.SaveAsync(Changes(added: [new TaxingSchemeDetail(0, " VAT 5% ", " VAT ", 5.123456m, true)]), Cancellation);
        var five = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Name == "VAT 5%");
        await UseCase<ISupplierEditor>(services).SaveAsync(
            new SupplierSaveRequest(new SupplierDetail(0, "Mills Co", null, null, null, null, null, null, null, null, true, null, five.Id), null), Cancellation);

        var naming = () => schemes.SaveAsync(Changes(added: [new TaxingSchemeDetail(0, "no tax", "Tax", 0m, true)]), Cancellation);
        var tooHigh = () => schemes.SaveAsync(Changes(added: [new TaxingSchemeDetail(0, "Double", "VAT", 100.5m, true)]), Cancellation);
        var noTaxName = () => schemes.SaveAsync(Changes(added: [new TaxingSchemeDetail(0, "Nameless", " ", 1m, true)]), Cancellation);
        var deleting = () => schemes.SaveAsync(Changes<TaxingSchemeDetail>(deleted: [five.Id]), Cancellation);

        seeded.Select(t => (t.Name, t.TaxName, t.Rate)).Should().Equal(("No Tax", "Tax", 0m), ("VAT", "VAT", 12m));
        (five.TaxName, five.Rate).Should().Be(("VAT", 5.1235m), "trimmed, and the rate to 4 decimals");
        await naming.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a taxing scheme named 'no tax'.*");
        await tooHigh.Should().ThrowAsync<BusinessRuleException>().WithMessage("A taxing scheme's rate is from 0 to 100%.");
        await noTaxName.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type the tax's name.");
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("VAT 5% is named by a supplier or a purchase order, so it can't be deleted*");
        await schemes.SaveAsync(Changes<TaxingSchemeDetail>(deleted: [seeded.Single(t => t.Name == "No Tax").Id]), Cancellation);
        (await schemes.GetAllAsync(Cancellation)).Select(t => t.Name).Should().Equal("VAT", "VAT 5%");
        services.GetRequiredService<RecordedChanges>().Published.Should().Contain((ChangeArea.TaxingSchemes, 0L));
    }

    private static LookupTableChanges<T> Changes<T>(IReadOnlyList<T>? added = null, IReadOnlyList<T>? updated = null, IReadOnlyList<int>? deleted = null)
        where T : class => new(added ?? [], updated ?? [], deleted ?? []);
}
