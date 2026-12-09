using AwesomeAssertions;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.QuickFind;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.QuickFind;

/// <summary>Find lists only what the signed-in user may see, each at its own address.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class QuickFindQueriesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Find_lists_what_the_user_may_see_each_at_its_address()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Suppliers)]));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Suppliers, "Name\r\nMills Co\r\n"), Cancellation);
        await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Items, "Code,Name,Standard Unit\r\nF1,Flour,kg\r\n"), Cancellation);
        var opening = await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Stock, "Code,Location,Quantity\r\nF1,Warehouse,5\r\n"), Cancellation);

        var everything = await UseCase<IQuickFindQueries>(admin).ReadAsync(Cancellation);
        var suppliersOnly = await UseCase<IQuickFindQueries>(clerk).ReadAsync(Cancellation);

        everything.Select(r => (r.Address.Split('/')[0], r.Name, r.Kind, r.Group)).Should().BeEquivalentTo(
        [
            ("items", "Flour", "Item", "F1"), ("suppliers", "Mills Co", "Supplier", (string?)null),
            ("stock-control", opening.FormNumber!, "Adjustment", "Opening stock, imported"),
        ]);
        everything.Single(r => r.Kind == "Adjustment").Address.Should().StartWith("stock-control/adjustments/");
        suppliersOnly.Select(r => r.Name).Should().Equal("Mills Co");
    }
}
