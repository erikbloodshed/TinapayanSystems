using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.RawMaterials;

/// <summary>
/// The Purchase Cost Setup's Supplier cells: each picks one of Settings → Suppliers, a name typed in any case picks the
/// supplier of that name, and a name that isn't one yet asks whether to add it, then lists it on every tab. A price, the
/// Price History and Basis hold the supplier by id, so a supplier renamed in Settings shows its new name everywhere.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class RawMaterialsStateSupplierTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private RawMaterialForm CreateState() => RawMaterialsViews.Create(CreateDbContextFactory()).Form!;

    /// <summary>Flour, priced per gram: Gold from <paramref name="supplierId"/>, and Silver from no one, the dearer.</summary>
    private async Task<int> SeedFlourAsync(int supplierId)
    {
        int categoryId;
        await using (var dbContext = CreateDbContext())
        {
            var category = new RawMaterialCategory { Name = "Dry goods" };
            dbContext.RawMaterialCategories.Add(category);
            await dbContext.SaveChangesAsync(Cancellation);
            categoryId = category.Id;
        }

        var flour = new RawMaterial { Name = "Flour", CategoryId = categoryId, Source = RawMaterialSource.Purchased, PreferredSupplierId = supplierId, PreferredBrand = "Gold" };
        return await new RawMaterialRepository(CreateDbContextFactory()).SaveAsync(
            flour, [BrandPriceEntry.PerBaseUnit("Gold", 0.05m, supplierId), BrandPriceEntry.PerBaseUnit("Silver", 0.06m)], addIns: null, Cancellation);
    }

    private static async Task OpenAsync(RawMaterialForm state, int id)
    {
        state.OpenRecord(id);
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.EditingName == "Flour", () => $"name={state.EditingName}");
    }

    private static string? SupplierOf(BrandPriceRow row) => row.SupplierPicker.Suppliers.NameOf(row.SupplierId);

    [Test]
    public Task A_saved_prices_supplier_shows_by_name_in_its_row_Basis_and_the_price_history() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();

        await OpenAsync(state, flourId);

        state.PurchaseCost.BrandPriceRows.Select(SupplierOf).Should().Equal("Mill A", null);
        state.PurchaseCost.CostFrom!.Label.Should().Be("Gold from Mill A");
        state.PurchaseCost.PurchaseCostSourceText.Should().Be("From Gold from Mill A, picked in Basis.");
        state.PriceLog.Entries.Single().Supplier.Should().Be("Mill A");
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task A_supplier_renamed_in_Settings_shows_its_new_name_after_the_load_and_is_still_the_Basis() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);

        await new SupplierRepository(CreateDbContextFactory()).UpdateAsync(new Supplier { Id = millA, Name = "Mill A Corporation" }, Cancellation);
        await state.View.LoadCommand.ExecuteAsync();

        state.PurchaseCost.BrandPriceRows.Select(SupplierOf).Should().Equal("Mill A Corporation", null);
        state.PurchaseCost.CostFrom!.Label.Should().Be("Gold from Mill A Corporation");
        state.PurchaseCost.PurchaseCostSourceText.Should().Be("From Gold from Mill A Corporation, picked in Basis.");
        state.PriceLog.Entries.Single().Supplier.Should().Be("Mill A Corporation");
        state.History.IsDirty.Should().BeFalse("a rename elsewhere is no edit of the form's");
    });

    [Test]
    public Task Typing_a_listed_suppliers_name_in_any_case_picks_it_without_asking_and_Undo_takes_it_back() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        await SupplierIdAsync("Mill B");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        var prompted = false;
        state.View.Suppliers.PromptForNew.RegisterHandler(interaction =>
        {
            prompted = true;
            interaction.SetOutput(null);
        });
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var silver = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Silver");

        state.PurchaseCost.SupplierPicker.Begin(silver);
        state.PurchaseCost.SupplierPicker.SearchText = "  mill B ";
        await state.PurchaseCost.SupplierPicker.CommitAsync();

        prompted.Should().BeFalse("it's a supplier already");
        SupplierOf(silver).Should().Be("Mill B");
        state.PurchaseCost.CostFromOptions.Select(o => o.Label).Should().Contain("Silver from Mill B");
        state.History.IsDirty.Should().BeTrue();

        await state.UndoCommand.ExecuteAsync();

        SupplierOf(state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Silver")).Should().BeNull();
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task Typing_a_new_name_asks_to_add_it_then_picks_it_lists_it_on_every_tab_and_saves_it() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        List<string> asked = [];
        state.View.Suppliers.PromptForNew.RegisterHandler(interaction =>
        {
            asked.Add(interaction.Input);
            interaction.SetOutput("Divisoria Trading ");
        });
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var silver = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Silver");

        state.PurchaseCost.SupplierPicker.Begin(silver);
        state.PurchaseCost.SupplierPicker.SearchText = "Divisoria";
        state.PurchaseCost.SupplierPicker.Pick(silver, null);
        await state.PurchaseCost.SupplierPicker.CommitAsync();

        asked.Should().Equal("Divisoria");
        SupplierOf(silver).Should().Be("Divisoria Trading");
        state.PurchaseCost.SupplierPicker.SearchText.Should().Be("Divisoria Trading", "the cell shows the supplier it now holds");
        state.SuccessMessage.Should().Be("Divisoria Trading was added.", "the view's parts speak through the form showing");
        state.View.Suppliers.Options.Select(s => s.Name).Should().Equal("Divisoria Trading", "Mill A");

        // Another tab's cells list it at once: the list is the view's.
        await state.View.NewCommand.ExecuteAsync();
        state.View.Form!.PurchaseCost.SupplierPicker.Suppliers.Options.Select(s => s.Name).Should().Contain("Divisoria Trading");

        state.View.OpenRecord(flourId);
        await state.SaveCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => !state.History.IsDirty, () => $"error={state.ErrorMessage ?? "none"}");
        await using var dbContext = CreateDbContext();
        var divisoria = await dbContext.Suppliers.SingleAsync(s => s.Name == "Divisoria Trading", Cancellation);
        (await dbContext.RawMaterialBrandPrices.SingleAsync(p => p.Brand == "Silver", Cancellation)).SupplierId.Should().Be(divisoria.Id);
    });

    [Test]
    public Task A_cancelled_prompt_puts_back_the_supplier_the_row_had_and_adds_nothing() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        state.View.Suppliers.PromptForNew.RegisterHandler(interaction => interaction.SetOutput(null));
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var gold = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Gold");

        // In the window's order: the name typed, then Tab, on which the cell hands over no pick (it lists no such name)
        // before it says it was left, and the leave settles the text.
        state.PurchaseCost.SupplierPicker.Begin(gold);
        state.PurchaseCost.SupplierPicker.SearchText = "Mill Z";
        state.PurchaseCost.SupplierPicker.Pick(gold, null);
        await state.PurchaseCost.SupplierPicker.CommitAsync();

        SupplierOf(gold).Should().Be("Mill A");
        state.PurchaseCost.SupplierPicker.SearchText.Should().Be("Mill A");
        state.View.Suppliers.Options.Select(s => s.Name).Should().Equal("Mill A");
        state.History.IsDirty.Should().BeFalse();
        state.UndoCommand.CanExecute().Should().BeFalse("the row never lost its supplier, so there's nothing to take back");
    });

    [Test]
    public Task Escape_after_typing_then_leaving_keeps_the_rows_supplier_and_asks_nothing() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        await SupplierIdAsync("Mill B");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        var prompted = false;
        state.View.Suppliers.PromptForNew.RegisterHandler(interaction =>
        {
            prompted = true;
            interaction.SetOutput("Zed");
        });
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var gold = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Gold");

        // In the window's order: a name typed, then Escape and leaving, on which the combo box answers no pick, and PickField
        // says the cell holds its supplier still (OnTyped), then that it was left.
        string[] typedBeforeEscape = ["Zed", "Mill B"];
        foreach (var typed in typedBeforeEscape)
        {
            state.PurchaseCost.SupplierPicker.Begin(gold);
            state.PurchaseCost.SupplierPicker.SearchText = typed;
            state.PurchaseCost.SupplierPicker.Pick(gold, null);
            state.PurchaseCost.SupplierPicker.SearchText = "Mill A";
            await state.PurchaseCost.SupplierPicker.CommitAsync();
        }

        prompted.Should().BeFalse();
        SupplierOf(gold).Should().Be("Mill A", "neither name typed before the Escape is added or picked");
        state.History.IsDirty.Should().BeFalse();
        state.View.Suppliers.Options.Select(s => s.Name).Should().Equal("Mill A", "Mill B");
    });

    [Test]
    public Task A_supplier_added_from_a_cell_then_deleted_in_Settings_reads_as_no_longer_listed_and_Save_says_so() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        state.View.Suppliers.PromptForNew.RegisterHandler(interaction => interaction.SetOutput(interaction.Input));
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var silver = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Silver");
        state.PurchaseCost.SupplierPicker.Begin(silver);
        state.PurchaseCost.SupplierPicker.SearchText = "New Mill";
        state.PurchaseCost.SupplierPicker.Pick(silver, null);
        await state.PurchaseCost.SupplierPicker.CommitAsync();
        var newMill = state.View.Suppliers.Options.Single(s => s.Name == "New Mill").Id;

        // Deleted in Settings while the form, unsaved, still names it: no saved price did, so the delete went through.
        await new SupplierRepository(CreateDbContextFactory()).DeleteAsync(newMill, Cancellation);
        await state.View.LoadCommand.ExecuteAsync();

        silver = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Silver");
        (silver.SupplierId, SupplierOf(silver)).Should().Be(((int?)newMill, (string?)null), "the unsaved pick is kept, its name gone");
        state.PurchaseCost.CostFromOptions.Select(o => o.Label).Should().Contain("Silver from a supplier no longer listed")
            .And.Contain("Gold from Mill A");

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("A supplier picked here, on a price or in Basis, has been deleted in Settings → Suppliers. Pick another, or leave it empty.");
        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterialBrandPrices.SingleAsync(p => p.Brand == "Silver", Cancellation)).SupplierId.Should().BeNull("nothing was saved");
    });

    [Test]
    public Task A_cell_emptied_by_hand_empties_the_rows_supplier_and_Basis_falls_back_to_the_dearest() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        var prompted = false;
        state.View.Suppliers.PromptForNew.RegisterHandler(interaction =>
        {
            prompted = true;
            interaction.SetOutput(null);
        });
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var gold = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Gold");

        // In the window's order: the combo box answers no pick as the text is rubbed out, before the empty text arrives;
        // then, left, PickField says the cell holds nothing.
        state.PurchaseCost.SupplierPicker.Begin(gold);
        state.PurchaseCost.SupplierPicker.Pick(gold, null);
        SupplierOf(gold).Should().Be("Mill A", "the no pick alone can't tell a cell rubbed out from Escape");
        state.PurchaseCost.SupplierPicker.SearchText = "";
        state.PurchaseCost.SupplierPicker.SearchText = "";
        await state.PurchaseCost.SupplierPicker.CommitAsync();

        prompted.Should().BeFalse();
        SupplierOf(gold).Should().BeNull();
        state.PurchaseCost.PurchaseCostSourceText.Should().StartWith("From Silver, the dearest", "Gold from Mill A, the Basis picked, has no price now");
        state.History.IsDirty.Should().BeTrue();
    });

    [Test]
    public Task The_same_supplier_brand_and_pack_twice_is_refused_naming_the_supplier() => UiThread.RunAsync(async () =>
    {
        var millA = await SupplierIdAsync("Mill A");
        var flourId = await SeedFlourAsync(millA);
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        await OpenAsync(state, flourId);
        var silver = state.PurchaseCost.BrandPriceRows.Single(r => r.Brand == "Silver");

        silver.SupplierId = millA;
        silver.Brand = "gold";
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("'Gold from Mill A' is priced twice for the same pack. Remove one.", "named as the first of them is");
    });
}
