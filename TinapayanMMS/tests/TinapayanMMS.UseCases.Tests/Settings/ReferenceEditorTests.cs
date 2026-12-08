using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Settings;

/// <summary>Settings' tables: units, categories, locations and Stores, read by anyone and saved with Settings' Edit.</summary>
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
    public async Task A_categorys_code_format_is_checked_and_kept_trimmed()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var categories = UseCase<ICategoryEditor>(services);

        var bad = () => categories.SaveAsync(Changes(added: [new CategoryDetail(0, "Flour", "FLR")]), Cancellation);
        await bad.Should().ThrowAsync<BusinessRuleException>().WithMessage("A code format has one run of #*");
        await categories.SaveAsync(Changes(added: [new CategoryDetail(0, " Flour ", " FLR-#### "), new CategoryDetail(0, "Dairy", " ")]), Cancellation);

        (await categories.GetAllAsync(Cancellation)).Select(c => (c.Name, c.CodeFormat)).Should().Equal(("Dairy", null), ("Flour", "FLR-####"));
    }

    [Test]
    public async Task A_location_keeps_its_sublocations_and_is_never_deleted()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var locations = UseCase<ILocationEditor>(services);
        var warehouse = (await locations.GetAllAsync(Cancellation)).Single();

        await locations.SaveAsync(
            Changes(added: [new LocationDetail(0, "Chiller", true, ["B2", " b2 ", "B1"])], updated: [warehouse with { Sublocations = ["A1", "A2"] }]),
            Cancellation);
        var stored = await locations.GetAllAsync(Cancellation);
        var deleting = () => locations.SaveAsync(Changes<LocationDetail>(deleted: [stored.Single(l => l.Name == "Chiller").Id]), Cancellation);

        stored.Select(l => (l.Name, string.Join(",", l.Sublocations))).Should().Equal(("Chiller", "B2,B1"), ("Warehouse", "A1,A2"));
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("A location is never deleted*");
    }

    [Test]
    public async Task Stores_near_expiry_days_are_kept_within_a_year()
    {
        using var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        var stores = UseCase<IStoresSettingsEditor>(services);
        var defaults = await stores.GetAsync(Cancellation);

        await stores.SaveAsync(new StoresSettingsDetail(14), Cancellation);
        var tooLong = () => stores.SaveAsync(new StoresSettingsDetail(400), Cancellation);

        defaults.NearExpiryDays.Should().Be(30);
        (await stores.GetAsync(Cancellation)).NearExpiryDays.Should().Be(14);
        await tooLong.Should().ThrowAsync<BusinessRuleException>().WithMessage("Near expiry is from 0 to 365 days.");
    }

    private static LookupTableChanges<T> Changes<T>(IReadOnlyList<T>? added = null, IReadOnlyList<T>? updated = null, IReadOnlyList<int>? deleted = null)
        where T : class => new(added ?? [], updated ?? [], deleted ?? []);
}
