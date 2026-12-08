using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Items;

/// <summary>The Items screen's state, over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_new_item_is_saved_with_its_units_and_suppliers_and_listed_under_its_category() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var state = await LoadedAsync(services);

        await state.NewCommand.ExecuteAsync();
        state.Category = state.Choices.Categories.Single();
        await state.WhenIdleAsync();
        state.NextCode.Should().Be("FLR-0001");
        state.Name = "Flour";
        state.StandardUnit = Unit(state, "kg");
        (state.PurchasingUnit, state.PurchasingFactor) = (Unit(state, "sk"), 25m);
        state.PurchasingText.Should().Be("sk (= 25 kg)");
        var row = state.NewSupplierRow();
        (row.Supplier, row.LastPrice) = (state.Choices.Suppliers.Single(), 1250m);
        state.Suppliers.Add(row);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (state.Picked!.Code, state.HasEdits).Should().Be(("FLR-0001", false));
        state.Suppliers.Single().LastPrice.Should().Be(1250m);
        state.Groups.Single().Should().Match<ItemGroup>(g => g.Category == "Flour" && g.Items.Single().Name == "Flour");
    });

    [Test]
    public Task A_form_being_typed_into_keeps_its_text_when_another_pc_saves() => UiThread.RunAsync(async () =>
    {
        using var services = await KeeperAsync();
        var state = await LoadedAsync(services);
        var kg = Unit(state, "kg");
        var id = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(Blank("Sugar", kg.Id) with { Code = "S1" }, null), Cancellation);
        await state.LoadCommand.ExecuteAsync();
        await state.PickAsync(id);
        state.Remarks = "Keep dry";

        var opened = await UseCase<IItemQueries>(services).GetAsync(id, Cancellation);
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(opened with { Description = "White" }, opened.UpdatedAt), Cancellation);
        await state.LoadCommand.ExecuteAsync();

        (state.Remarks, state.Description).Should().Be(("Keep dry", ""));
        state.Filter = "s1";
        state.Groups.SelectMany(g => g.Items).Single().Name.Should().Be("Sugar");
        state.Filter = "flour";
        state.Groups.Should().BeEmpty();
    });

    private static UnitOfMeasureDetail Unit(ItemsState state, string abbreviation) => state.Choices.Units.Single(u => u.Abbreviation == abbreviation);

    private static async Task<ItemsState> LoadedAsync(ServiceProvider services)
    {
        var state = new ItemsState(UseCase<IItemQueries>(services), UseCase<IItemEditor>(services), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }

    private async Task<ServiceProvider> KeeperAsync()
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true)]));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await UseCase<ICategoryEditor>(services).SaveAsync(new([new CategoryDetail(0, "Flour", "FLR-####")], [], []), Cancellation);
        await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        return services;
    }

    private static ItemDetail Blank(string name, int unitId) => new(
        0, string.Empty, name, null, null, unitId, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []);
}
