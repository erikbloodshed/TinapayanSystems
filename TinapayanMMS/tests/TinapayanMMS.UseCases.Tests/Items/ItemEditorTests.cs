using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Repositories;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Items;

/// <summary>The Items screen's use cases, and the import from TinapayanRMS (docs/adr/0020, docs/adr/0021).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_save_keeps_the_items_category_and_leaves_its_suppliers_to_the_orders()
    {
        using var services = await KeeperAsync();
        var (kg, sack, flourCategory, mills) = await SeedReferenceAsync(services);

        var id = await UseCase<IItemEditor>(services).SaveAsync(
            new ItemSaveRequest(New("Flour", kg) with { CategoryId = flourCategory, PurchasingUnitId = sack, PurchasingFactor = 25m }, null),
            Cancellation);
        await SeedSupplierPriceAsync(id, mills, 1250m, VatType.Inclusive);
        var opened = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(opened with { Suppliers = [] }, opened.UpdatedAt), Cancellation);

        var saved = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
        (saved.CategoryId, saved.PurchasingFactor).Should().Be(((int?)flourCategory, (decimal?)25m));
        saved.Suppliers.Should().Equal(new CatalogEntry(mills, 1250m, VatType.Inclusive));
        (await UseCase<IItemQueries>(services).GetCatalogAsync(mills, Cancellation)).Single().ItemName.Should().Be("Flour");
        services.GetRequiredService<RecordedChanges>().Published[^1].Should().Be((ChangeArea.Items, (long)id));
    }

    [Test]
    public async Task Another_purchasing_unit_makes_the_suppliers_prices_ones_of_it()
    {
        using var services = await KeeperAsync();
        var (kg, sack, _, mills) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        var id = await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg) with { PurchasingUnitId = sack, PurchasingFactor = 25m }, null), Cancellation);
        await SeedSupplierPriceAsync(id, mills, 1250m);
        async Task<decimal?> PriceAfterAsync(int? unit, decimal? factor)
        {
            var item = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
            await editor.SaveAsync(new ItemSaveRequest(item with { PurchasingUnitId = unit, PurchasingFactor = factor }, item.UpdatedAt), Cancellation);
            return (await UseCase<IItemQueries>(services).GetAsync(id, Cancellation)).Suppliers.Single().LastPrice;
        }

        (await PriceAfterAsync(sack, 50m)).Should().Be(1250m, "a sack still costs what it did, whatever it holds");
        (await PriceAfterAsync(null, null)).Should().Be(25m, "a kg of a sack of 50");
        (await PriceAfterAsync(sack, 20m)).Should().Be(500m);
    }

    [Test]
    public async Task A_standard_unit_the_prices_are_of_doesnt_change_without_a_conversion()
    {
        using var services = await KeeperAsync();
        var (kg, sack, _, mills) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        var id = await editor.SaveAsync(new ItemSaveRequest(New("Sugar", kg), null), Cancellation);
        await SeedSupplierPriceAsync(id, mills, 52.75m);
        var item = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);

        var changing = () => editor.SaveAsync(new ItemSaveRequest(item with { StandardUnitId = sack }, item.UpdatedAt), Cancellation);

        await changing.Should().ThrowAsync<BusinessRuleException>().WithMessage("Sugar has stock, forms or prices in its standard unit*");
    }

    [Test]
    public async Task A_price_with_no_VAT_said_follows_the_suppliers_scheme_while_its_in_use()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        var taxed = await UseCase<ISupplierEditor>(services).SaveAsync(
            new SupplierSaveRequest(new(0, "Taxed Co", null, null, null, null, null, null, null, null, true, null, TaxingScheme.VatId), null), Cancellation);
        var id = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(New("Sugar", kg), null), Cancellation);
        await SeedSupplierPriceAsync(id, taxed, 52.75m);
        async Task<(VatType, VatType)> ShownAsync() => (
            (await UseCase<IItemQueries>(services).GetAsync(id, Cancellation)).Suppliers.Single().SupplierVat,
            (await UseCase<IItemQueries>(services).GetCatalogAsync(taxed, Cancellation)).Single().VatType);

        (await ShownAsync()).Should().Be((VatType.Exclusive, VatType.Exclusive));
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Set<TaxingScheme>().Where(t => t.Id == TaxingScheme.VatId).ExecuteUpdateAsync(set => set.SetProperty(t => t.IsActive, false), Cancellation);
        }

        (await ShownAsync()).Should().Be((VatType.NoVat, VatType.NoVat));
    }

    [Test]
    public async Task An_orders_price_waits_for_an_items_save_and_is_of_its_new_purchasing_unit()
    {
        using var services = await KeeperAsync();
        var (kg, sack, _, mills) = await SeedReferenceAsync(services);
        var id = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(New("Flour", kg) with { PurchasingUnitId = sack, PurchasingFactor = 25m }, null), Cancellation);
        await using var saving = CreateDbContext();
        await using var transaction = await saving.Database.BeginTransactionAsync(Cancellation);
        await saving.Items.Where(i => i.Id == id).ExecuteUpdateAsync(set => set.SetProperty(i => i.PurchasingFactor, 10m), Cancellation);

        var pricing = Task.Run(() => new ItemRepository(CreateDbContextFactory()).SetLastPriceAsync(id, mills, 1300m, 25m, VatType.NoVat, Cancellation), Cancellation);
        await Task.WhenAny(pricing, Task.Delay(500, Cancellation));
        var waited = !pricing.IsCompleted;
        await transaction.CommitAsync(Cancellation);
        await pricing;

        waited.Should().BeTrue();
        (await UseCase<IItemQueries>(services).GetAsync(id, Cancellation)).Suppliers.Single().LastPrice.Should().Be(520m);
    }

    [Test]
    public async Task Two_items_cant_share_a_name_whatever_their_capitals()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg), null), Cancellation);

        var sameName = () => editor.SaveAsync(new ItemSaveRequest(New("FLOUR", kg), null), Cancellation);

        await sameName.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already an item named Flour.*");
    }

    [Test]
    public async Task A_unit_an_item_uses_cant_be_deleted()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(New("Flour", kg), null), Cancellation);

        var deleting = () => UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([], [], [kg]), Cancellation);

        (await deleting.Should().ThrowAsync<Exception>()).Which.Should().Match<Exception>(ex => Failure.Of(ex).Text == Failure.InUseText);
    }

    [Test]
    public async Task A_save_over_one_made_since_is_refused_and_the_link_to_rms_isnt_the_forms_to_set()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        var id = await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg) with { RmsMaterialId = 7 }, null), Cancellation);
        var opened = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
        await editor.SaveAsync(new ItemSaveRequest(opened with { Description = "Bread flour" }, opened.UpdatedAt), Cancellation);

        var stale = () => editor.SaveAsync(new ItemSaveRequest(opened with { Remarks = "x" }, opened.UpdatedAt), Cancellation);

        await stale.Should().ThrowAsync<SavedSinceException>();
        (await UseCase<IItemQueries>(services).GetAsync(id, Cancellation)).RmsMaterialId.Should().BeNull("the form never sets the link, so it's kept as stored");
    }

    [Test]
    public async Task The_lists_rename_and_moves_are_saved_at_once_and_refused_over_a_save_made_since()
    {
        using var services = await KeeperAsync();
        var (kg, _, flourCategory, _) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        var id = await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg), null), Cancellation);
        var opened = (await UseCase<IItemQueries>(services).ListAsync(Cancellation)).Single();

        await editor.RenameAsync(new ItemRename(id, " Bread Flour ", [new ApplicationCore.Rules.SavedVersionCheck(id, opened.UpdatedAt!.Value)]), Cancellation);
        var stale = () => editor.MoveAsync(new ItemMoves([new ItemMove(id, flourCategory)], [new ApplicationCore.Rules.SavedVersionCheck(id, opened.UpdatedAt!.Value)]), Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
        await editor.MoveAsync(new ItemMoves([new ItemMove(id, flourCategory)], []), Cancellation);

        var saved = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
        (saved.Name, saved.CategoryId).Should().Be(("Bread Flour", (int?)flourCategory));
        services.GetRequiredService<RecordedChanges>().Published.Should().Contain((ChangeArea.Items, (long)id));
    }

    [Test]
    public async Task Items_need_the_items_rights()
    {
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Items)]));
        using var none = UseCasesAs(await SeedUserAsync("none"));

        var saving = () => UseCase<IItemEditor>(viewer).SaveAsync(new ItemSaveRequest(New("Flour", 1), null), Cancellation);
        var listing = () => UseCase<IItemQueries>(none).ListAsync(Cancellation);

        await saving.Should().ThrowAsync<NoRightException>();
        await listing.Should().ThrowAsync<NoRightException>();
        (await UseCase<IItemQueries>(viewer).ListAsync(Cancellation)).Should().BeEmpty();
    }

    private async Task<ServiceProvider> KeeperAsync() =>
        UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true)]));

    private static async Task<(int Kg, int Sack, int FlourCategory, int Mills)> SeedReferenceAsync(ServiceProvider services)
    {
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await UseCase<ICategoryEditor>(services).SaveAsync(new([new CategoryDetail(0, "Flour")], [], []), Cancellation);
        var mills = await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation);
        var category = (await UseCase<ICategoryEditor>(services).GetAllAsync(Cancellation)).Single();
        return (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id, category.Id, mills);
    }

    private static ItemDetail New(string name, int standardUnitId) => new(
        0, name, null, null, standardUnitId, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []);
}
