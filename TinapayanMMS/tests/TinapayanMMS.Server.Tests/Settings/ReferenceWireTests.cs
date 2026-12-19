using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Server.Tests.Settings;

/// <summary>Settings' tables and the suppliers over the wire: each method's round trip.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReferenceWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task Settings_tables_go_over_the_wire_and_come_back_as_stored()
    {
        using var pc = await SignedInPcAsync();

        await On<IUnitOfMeasureEditor>(pc).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        await On<ICategoryEditor>(pc).SaveAsync(new([new CategoryDetail(0, "Flour")], [], []), Cancellation);
        var warehouse = (await On<ILocationEditor>(pc).GetAllAsync(Cancellation)).Single();
        await On<ILocationEditor>(pc).SaveAsync(new([], [warehouse with { Sublocations = ["A1"] }], []), Cancellation);
        await On<IDepartmentEditor>(pc).SaveAsync(new([new DepartmentDetail(0, "Production", true)], [], []), Cancellation);
        await On<IStoresSettingsEditor>(pc).SaveAsync(new StoresSettingsDetail(new ReceivingFields(Sublocation: true, Temperature: false), AllowsNegativeStock: true), Cancellation);

        (await On<IUnitOfMeasureEditor>(pc).GetAllAsync(Cancellation)).Single().Abbreviation.Should().Be("kg");
        (await On<ICategoryEditor>(pc).GetAllAsync(Cancellation)).Single().Name.Should().Be("Flour");
        (await On<ILocationEditor>(pc).GetAllAsync(Cancellation)).Single().Sublocations.Should().Equal("A1");
        (await On<IDepartmentEditor>(pc).GetAllAsync(Cancellation)).Single().Should().Match<DepartmentDetail>(d => d.Name == "Production" && d.IsActive);
        (await On<IStoresSettingsEditor>(pc).GetAsync(Cancellation)).Should().Be(new StoresSettingsDetail(new ReceivingFields(Sublocation: true, Temperature: false), AllowsNegativeStock: true));
    }

    [Test]
    public async Task A_supplier_goes_over_the_wire_and_a_refusal_comes_back_in_its_words()
    {
        using var pc = await SignedInPcAsync();
        var supplier = new SupplierDetail(0, "Mills Co", "Rosa", "555", null, null, null, "COD", 2, null, true, null);

        var id = await On<ISupplierEditor>(pc).SaveAsync(new SupplierSaveRequest(supplier, null), Cancellation);
        var again = () => On<ISupplierEditor>(pc).SaveAsync(new SupplierSaveRequest(supplier, null), Cancellation);

        (await On<ISupplierEditor>(pc).ListAsync(Cancellation)).Single().Should().BeEquivalentTo(supplier with { Id = id }, o => o.Excluding(s => s.UpdatedAt));
        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a supplier named Mills Co.");
    }

    private async Task<Microsoft.Extensions.DependencyInjection.ServiceProvider> SignedInPcAsync()
    {
        await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true)]);
        var pc = NewPc();
        await On<ISignIn>(pc).SignInAsync(new SignInRequest("keeper", TestPassword, "PC"), Cancellation);
        return pc;
    }
}
