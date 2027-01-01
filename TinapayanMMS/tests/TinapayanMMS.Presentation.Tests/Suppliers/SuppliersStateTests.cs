using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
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
    public Task Closed_while_its_save_runs_the_form_waits_for_it_and_asks_nothing() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items)]));
        var editor = new HeldSaves(UseCase<ISupplierEditor>(services));
        var state = new SuppliersState(editor, UseCase<IItemQueries>(services), UseCase<ITaxingSchemeEditor>(services), Logger);
        var asked = 0;
        state.ConfirmUnsavedChanges.RegisterHandler(question =>
        {
            asked++;
            question.SetOutput(UnsavedChangesAnswer.Cancel);
        });
        await state.LoadCommand.ExecuteAsync();
        state.Name = "Mills Co";

        var saving = state.SaveCommand.ExecuteAsync();
        state.HasEdits.Should().BeTrue("the save is not back yet");
        var closing = state.ResolveUnsavedChangesAsync(revert: true);
        closing.IsCompleted.Should().BeFalse("it waits for the save");
        editor.LetGo.SetResult();
        var mayClose = await closing;
        await saving;

        (mayClose, asked).Should().Be((true, 0));
        state.Suppliers.Should().ContainSingle(s => s.Name == "Mills Co");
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

    [Test]
    public Task The_picked_suppliers_tables_follow_an_order_received_while_the_form_is_typed_into() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Receiving, edit: true), Right(AccessArea.Settings, edit: true),
        ]));
        var editor = UseCase<ISupplierEditor>(services);
        var mills = await editor.SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var other = await editor.SaveAsync(new SupplierSaveRequest(new(0, "Other Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        var sugar = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(new(
            0, "Sugar", null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        var state = new SuppliersState(editor, UseCase<IItemQueries>(services), UseCase<ITaxingSchemeEditor>(services), Logger);
        await state.LoadCommand.ExecuteAsync();
        state.PickById(mills);
        state.Terms = "COD";

        var id = await UseCase<IPurchaseOrderEditor>(services).SaveAsync(new PurchaseOrderSaveRequest(new(
            0, null, PurchaseOrderStatus.Placed, new DateOnly(2026, 12, 22), mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, sugar, kg, 10m, 48m)]), null), Cancellation);
        var placed = await UseCase<IPurchaseOrderQueries>(services).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderStockEditor>(services).SaveAsync(new PurchaseOrderStockRequest(
            id, [Came(sugar, kg, 10m) with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = new DateOnly(2026, 12, 23) }], placed.UpdatedAt), Cancellation);
        await state.LoadCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Terms.Should().Be("COD", "what is typed stays");
        state.Products.Select(p => (p.ItemName, p.LastPrice)).Should().Equal(("Sugar", (decimal?)48m));
        state.Orders.Select(o => (o.Number, o.Total)).Should().Equal(("PO-2026-0001", 480m));

        state.SelectedTab = 2;
        state.PickById(other);
        await state.WhenIdleAsync();
        (state.Products.Count, state.Orders.Count, state.SelectedTab).Should().Be((0, 0, 2), "another supplier's own, on the same tab");
        await state.NewCommand.ExecuteAsync();
        state.SelectedTab.Should().Be(SuppliersState.InformationTab, "a new supplier is typed there");
    });

    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    /// <summary>
    /// The editor, its saves held until they're let go: against the database alone a save can be back before the test's
    /// next line, when each of its answers is there as it's asked for.
    /// </summary>
    private sealed class HeldSaves(ISupplierEditor editor) : ISupplierEditor
    {
        public TaskCompletionSource LetGo { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<SupplierDetail>> ListAsync(CancellationToken cancellationToken) => editor.ListAsync(cancellationToken);

        public Task<IReadOnlyList<SupplierOrder>> GetOrdersAsync(int supplierId, CancellationToken cancellationToken) =>
            editor.GetOrdersAsync(supplierId, cancellationToken);

        public async Task<int> SaveAsync(SupplierSaveRequest request, CancellationToken cancellationToken)
        {
            await LetGo.Task;
            return await editor.SaveAsync(request, cancellationToken);
        }
    }
}
