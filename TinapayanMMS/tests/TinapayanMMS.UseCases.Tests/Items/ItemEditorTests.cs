using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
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
    public async Task A_new_item_with_no_code_takes_its_categorys_next_and_keeps_its_catalog()
    {
        using var services = await KeeperAsync();
        var (kg, sack, flourCategory, mills) = await SeedReferenceAsync(services);

        var id = await UseCase<IItemEditor>(services).SaveAsync(
            new ItemSaveRequest(New("Flour", kg) with { CategoryId = flourCategory, PurchasingUnitId = sack, PurchasingFactor = 25m, Suppliers = [new CatalogEntry(mills, "MC-1", null, null, 1250m, 2)] }, null),
            Cancellation);

        var saved = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
        (saved.Code, saved.PurchasingFactor).Should().Be(("FLR-0001", (decimal?)25m));
        saved.Suppliers.Should().Equal(new CatalogEntry(mills, "MC-1", null, null, 1250m, 2));
        (await UseCase<IItemQueries>(services).NextCodeAsync(flourCategory, Cancellation)).Text.Should().Be("FLR-0002");
        (await UseCase<IItemQueries>(services).GetCatalogAsync(mills, Cancellation)).Single().ItemName.Should().Be("Flour");
        services.GetRequiredService<RecordedChanges>().Published[^1].Should().Be((ChangeArea.Items, (long)id));
    }

    [Test]
    public async Task Two_items_cant_share_a_code_or_a_name_whatever_their_capitals()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg) with { Code = "F1" }, null), Cancellation);

        var sameCode = () => editor.SaveAsync(new ItemSaveRequest(New("Sugar", kg) with { Code = "f1" }, null), Cancellation);
        var sameName = () => editor.SaveAsync(new ItemSaveRequest(New("FLOUR", kg) with { Code = "F2" }, null), Cancellation);

        await sameCode.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour already has the code F1.*");
        await sameName.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already an item named Flour.*");
    }

    [Test]
    public async Task A_unit_an_item_uses_cant_be_deleted()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(New("Flour", kg) with { Code = "F1" }, null), Cancellation);

        var deleting = () => UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([], [], [kg]), Cancellation);

        (await deleting.Should().ThrowAsync<Exception>()).Which.Should().Match<Exception>(ex => Failure.Of(ex).Text == Failure.InUseText);
    }

    [Test]
    public async Task A_save_over_one_made_since_is_refused_and_the_link_to_rms_isnt_the_forms_to_set()
    {
        using var services = await KeeperAsync();
        var (kg, _, _, _) = await SeedReferenceAsync(services);
        var editor = UseCase<IItemEditor>(services);
        var id = await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg) with { Code = "F1", RmsMaterialId = 7 }, null), Cancellation);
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
        var id = await editor.SaveAsync(new ItemSaveRequest(New("Flour", kg) with { Code = "F1" }, null), Cancellation);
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
        await UseCase<ICategoryEditor>(services).SaveAsync(new([new CategoryDetail(0, "Flour", "FLR-####")], [], []), Cancellation);
        var mills = await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation);
        var category = (await UseCase<ICategoryEditor>(services).GetAllAsync(Cancellation)).Single();
        return (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id, category.Id, mills);
    }

    private static ItemDetail New(string name, int standardUnitId) => new(
        0, string.Empty, name, null, null, standardUnitId, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []);
}
