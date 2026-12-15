using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Suppliers;

/// <summary>The Suppliers screen's state, over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SuppliersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_new_supplier_is_saved_and_shown_as_picked() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items)]));
        var state = new SuppliersState(UseCase<ISupplierEditor>(services), UseCase<IItemQueries>(services), UseCase<ITaxingSchemeEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();

        await state.NewCommand.ExecuteAsync();
        (state.Name, state.Phone, state.LeadTimeDays) = ("Mills Co", " 555 ", 3m);
        state.TaxingSchemeChoices.Select(t => t.Name).Should().Equal("No Tax", "VAT");
        state.TaxingScheme = state.TaxingSchemeChoices.Single(t => t.Name == "VAT");
        state.HasEdits.Should().BeTrue();
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Picked!.Name.Should().Be("Mills Co");
        (state.Picked.TaxingSchemeId, state.TaxingScheme?.Name).Should().Be(((int?)1, "VAT"), "their orders start on VAT");
        (state.Phone, state.LeadTimeDays, state.HasEdits).Should().Be(("555", (decimal?)3m, false));
        state.SuccessMessage.Should().Be("Mills Co is saved.");
    });

    [Test]
    public Task An_inactive_supplier_is_listed_only_when_asked_for() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items)]));
        var editor = UseCase<ISupplierEditor>(services);
        await editor.SaveAsync(new SupplierSaveRequest(new(0, "Old Mills", null, null, null, null, null, null, null, null, false, null), null), Cancellation);
        await editor.SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var state = new SuppliersState(editor, UseCase<IItemQueries>(services), UseCase<ITaxingSchemeEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();

        var shown = state.Listed.Select(s => s.Name).ToList();
        state.ShowInactive = true;

        shown.Should().Equal("Mills Co");
        state.Listed.Select(s => s.Name).Should().Equal("Mills Co", "Old Mills");
    });

    [Test]
    public Task A_form_being_typed_into_keeps_its_text_when_another_pc_saves_and_its_save_is_refused() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items)]));
        var editor = UseCase<ISupplierEditor>(services);
        await editor.SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var state = new SuppliersState(editor, UseCase<IItemQueries>(services), UseCase<ITaxingSchemeEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();
        state.Pick(state.Suppliers.Single());
        state.Terms = "COD";

        var opened = (await editor.ListAsync(Cancellation)).Single();
        await editor.SaveAsync(new SupplierSaveRequest(opened with { Phone = "555" }, opened.UpdatedAt), Cancellation);
        await state.LoadCommand.ExecuteAsync();
        await state.SaveCommand.ExecuteAsync();

        state.Terms.Should().Be("COD");
        state.ErrorMessage.Should().Contain("Mills Co");
    });

    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();
}
