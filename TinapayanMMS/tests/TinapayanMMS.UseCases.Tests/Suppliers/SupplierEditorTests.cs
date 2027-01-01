using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Suppliers;

/// <summary>ISupplierEditor: the Suppliers screen.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SupplierEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_supplier_is_kept_trimmed_and_its_save_published()
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true)]));
        var editor = UseCase<ISupplierEditor>(services);

        var id = await editor.SaveAsync(new SupplierSaveRequest(New(" Mills Co ") with { Phone = "  ", Terms = " 30 days ", LeadTimeDays = 3 }, null), Cancellation);

        var saved = (await editor.ListAsync(Cancellation)).Single();
        (saved.Id, saved.Name, saved.Phone, saved.Terms, saved.LeadTimeDays).Should().Be((id, "Mills Co", (string?)null, "30 days", (int?)3));
        services.GetRequiredService<RecordedChanges>().Published.Should().Equal((ChangeArea.Suppliers, (long)id));
    }

    [Test]
    public async Task Two_suppliers_cant_share_a_name()
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true)]));
        var editor = UseCase<ISupplierEditor>(services);
        await editor.SaveAsync(new SupplierSaveRequest(New("Mills Co"), null), Cancellation);

        var saving = () => editor.SaveAsync(new SupplierSaveRequest(New("MILLS CO"), null), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("There is already a supplier named Mills Co.");
    }

    [Test]
    public async Task A_save_over_one_made_since_it_was_opened_is_refused()
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true)]));
        var editor = UseCase<ISupplierEditor>(services);
        var id = await editor.SaveAsync(new SupplierSaveRequest(New("Mills Co"), null), Cancellation);
        var opened = (await editor.ListAsync(Cancellation)).Single();
        await editor.SaveAsync(new SupplierSaveRequest(opened with { Phone = "555" }, opened.UpdatedAt), Cancellation);

        var saving = () => editor.SaveAsync(new SupplierSaveRequest(opened with { Terms = "COD" }, opened.UpdatedAt), Cancellation);

        await saving.Should().ThrowAsync<SavedSinceException>();
        id.Should().Be(opened.Id);
    }

    [Test]
    public async Task Viewing_suppliers_needs_the_view_right_and_saving_the_edit_right()
    {
        using var services = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Suppliers)]));
        using var none = UseCasesAs(await SeedUserAsync("none"));

        var saving = () => UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(New("Mills Co"), null), Cancellation);
        var listing = () => UseCase<ISupplierEditor>(none).ListAsync(Cancellation);

        await saving.Should().ThrowAsync<NoRightException>();
        await listing.Should().ThrowAsync<NoRightException>();
    }

    [Test]
    public async Task A_lead_time_is_within_a_year()
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true)]));

        var saving = () => UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(New("Mills Co") with { LeadTimeDays = -1 }, null), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("A lead time is from 0 to 365 days.");
    }

    private static SupplierDetail New(string name) => new(0, name, null, null, null, null, null, null, null, null, true, null);
}
