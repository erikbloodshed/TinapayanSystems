using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Items;

/// <summary>An item's Standard Unit picker (ItemForm.PickStandardUnitAsync): a saved item's change asks its conversion (docs/adr/0044).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemFormStandardUnitTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_saved_items_new_unit_is_asked_converts_its_figures_as_one_step_and_its_save_converts_its_stock() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(services), new ReceiptDetail(0, null, ReceiptStatus.Draft, new DateOnly(2026, 12, 9), await MillsAsync(services),
            null, null, null, null, null, [new ReceiptLineDetail(flour, await UnitAsync(services, "sk"), 2m, "L1", null, Location.WarehouseId, string.Empty, null, false, null)]));
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        var asked = new List<StandardUnitQuestion>();
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(1000m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "g"));

        var question = asked.Single();
        (question.From.Abbreviation, question.To.Abbreviation, question.Suggested).Should().Be(("kg", "g", (decimal?)null));
        question.Rows.Should().Equal(
            new ConversionPreview("On hand", 50m), new ConversionPreview("One sack (bought in)", 25m, ConvertedKind.Factor), new ConversionPreview("Reorder point", 20m));
        (form.StandardUnit!.Abbreviation, form.PurchasingFactor, form.ReorderPoint, form.StandardUnitConversion).Should().Be(("g", (decimal?)25_000m, (decimal?)20_000m, (decimal?)1000m));

        form.TryUndo().Should().BeTrue();
        (form.StandardUnit!.Abbreviation, form.PurchasingFactor, form.ReorderPoint, form.StandardUnitConversion).Should().Be(("kg", (decimal?)25m, (decimal?)20m, (decimal?)null));
        form.TryRedo().Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.StandardUnit!.Abbreviation, form.StandardUnitConversion, form.HasUnsavedChanges).Should().Be(("g", (decimal?)null, false));
        (await UseCase<IStockQueries>(services).GetItemStockAsync(flour, Cancellation)).Total.Should().Be(50_000m);
        (await UseCase<IItemQueries>(services).GetAsync(flour, Cancellation)).PurchasingFactor.Should().Be(25_000m);
    });

    [Test]
    public Task Cancel_leaves_the_unit_and_records_nothing() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        form.AskStandardUnitConversion.RegisterHandler(q => q.SetOutput(null));

        await form.PickStandardUnitAsync(UnitIn(view, "g"));

        (form.StandardUnit!.Abbreviation, form.PurchasingFactor, form.HasUnsavedChanges, form.History.CanUndo).Should().Be(("kg", (decimal?)25m, false, false));
    });

    [Test]
    public Task Picking_the_saved_unit_again_asks_nothing_and_puts_the_figures_back() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        var asked = 0;
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            asked++;
            q.SetOutput(1000m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "g"));
        await form.PickStandardUnitAsync(UnitIn(view, "kg"));

        asked.Should().Be(1);
        (form.PurchasingFactor, form.ReorderPoint, form.StandardUnitConversion, form.HasUnsavedChanges).Should().Be(((decimal?)25m, (decimal?)20m, (decimal?)null, false));
    });

    [Test]
    public Task The_box_rubbed_out_keeps_the_conversion_so_the_next_pick_asks_from_the_saved_unit() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        var asked = new List<StandardUnitQuestion>();
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(q.Input.To.Abbreviation == "g" ? 1000m : 0.04m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "g"));
        await form.PickStandardUnitAsync(null);
        await form.PickStandardUnitAsync(UnitIn(view, "kg"));

        asked.Should().ContainSingle("kg is the saved unit");
        (form.PurchasingFactor, form.ReorderPoint, form.StandardUnitConversion).Should().Be(((decimal?)25m, (decimal?)20m, (decimal?)null), "the figures were still in g");

        await form.PickStandardUnitAsync(UnitIn(view, "g"));
        await form.PickStandardUnitAsync(null);
        await form.PickStandardUnitAsync(UnitIn(view, "sk"));

        (asked[^1].From.Abbreviation, asked[^1].Rows.Single(r => r.Label == "Reorder point").Before).Should().Be(("kg", 20m), "asked from the saved unit, the figures as they are in it");
        (form.PurchasingFactor, form.ReorderPoint, form.StandardUnitConversion).Should().Be(((decimal?)1m, (decimal?)0.8m, (decimal?)0.04m));
    });

    [Test]
    public Task A_figure_that_wouldnt_convert_exactly_is_said_and_keeps_the_unit() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        form.ReorderPoint = 12.3456m;
        string? problem = null;
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            problem = q.Input.ProblemWith(0.04m);
            q.SetOutput(0.04m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "sk"));

        problem.Should().StartWith("Reorder point would be 0.493824 sk").And.Contain("more than 4 decimals");
        form.ErrorMessage.Should().Be(problem, "the form refuses what the question said");
        (form.StandardUnit!.Abbreviation, form.ReorderPoint, form.StandardUnitConversion).Should().Be(("kg", (decimal?)12.3456m, (decimal?)null));
    });

    [Test]
    public Task A_conversion_finer_than_six_decimals_is_said_and_not_taken() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        string? problem = null;
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            problem = q.Input.ProblemWith(0.0000015m);
            q.SetOutput(0.0000015m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "g"));

        problem.Should().Be("How many g one kg is must be above 0, at most a million, with at most 6 decimals.", "as the save would refuse it");
        (form.ErrorMessage, form.StandardUnit!.Abbreviation, form.StandardUnitConversion).Should().Be((problem, "kg", (decimal?)null));
    });

    [Test]
    public Task A_price_saved_per_kg_is_converted_with_a_purchasing_unit_picked_alongside_and_keeps_its_day() => UiThread.RunAsync(async () =>
    {
        var (services, _) = await WorldAsync();
        using var __ = services;
        var sugar = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(new(
            0, "S1", "Sugar", null, null, await UnitAsync(services, "kg"), null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(await MillsAsync(services), null, null, null, 52.75m, null)]), null), Cancellation);
        var pricedOn = new DateOnly(2026, 6, 1);
        await using (var db = CreateDbContext())
        {
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.PricedOn, pricedOn), Cancellation);
        }

        using var view = await OpenedAsync(services, sugar);
        var form = view.Form!;
        form.AskStandardUnitConversion.RegisterHandler(q => q.SetOutput(1000m));

        form.PurchasingUnit = UnitIn(view, "sk");
        form.PurchasingFactor = 25m;
        await form.PickStandardUnitAsync(UnitIn(view, "g"));
        await form.SaveCommand.ExecuteAsync();

        (form.ErrorMessage, form.PurchasingFactor).Should().Be(((string?)null, (decimal?)25_000m));
        await using var read = CreateDbContext();
        (await read.Set<SupplierItem>().AsNoTracking().Select(s => new { s.LastPrice, s.PricedOn }).SingleAsync(Cancellation))
            .Should().Be(new { LastPrice = (decimal?)0.0528m, PricedOn = (DateOnly?)pricedOn }, "saved per kg, it's converted as the save converts it, not priced anew");
    });

    [Test]
    public Task A_price_per_the_standard_unit_is_converted_and_comes_back_as_saved() => UiThread.RunAsync(async () =>
    {
        var (services, _) = await WorldAsync();
        using var __ = services;
        var mills = await MillsAsync(services);
        var sugar = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(new(
            0, "S1", "Sugar", null, null, await UnitAsync(services, "kg"), null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 52.75m, null)]), null), Cancellation);
        using var view = await OpenedAsync(services, sugar);
        var form = view.Form!;
        StandardUnitQuestion? asked = null;
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            asked = q.Input;
            q.SetOutput(1000m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "g"));
        var inGrams = form.Suppliers.Single(r => !r.IsBlank).LastPrice;
        await form.PickStandardUnitAsync(UnitIn(view, "kg"));

        asked!.Rows.Should().Equal(new ConversionPreview("Mills Co's last price, per kg", 52.75m, ConvertedKind.Price));
        asked.Rows.Single().After(1000m).Should().Be(0.0528m);
        inGrams.Should().Be(0.0528m, "a price per g, rounded as every price rescaled is");
        (form.Suppliers.Single(r => !r.IsBlank).LastPrice, form.HasUnsavedChanges).Should().Be(((decimal?)52.75m, false), "not 52.8: the saved price back");
    });

    [Test]
    public Task An_answer_given_as_the_item_is_read_again_is_not_taken() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        form.AskStandardUnitConversion.RegisterHandler(async q =>
        {
            // Another PC saves the item while the question is open; the form, unchanged, follows it.
            var saved = await UseCase<IItemQueries>(services).GetAsync(flour, Cancellation);
            await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(saved with { ReorderPoint = 30m }, saved.UpdatedAt), Cancellation);
            await view.LoadCommand.ExecuteAsync();
            await view.WhenIdleAsync();
            form.ReorderPoint.Should().Be(30m, "the form, unchanged, follows the save (the view waited on: the form is busy asking)");
            q.SetOutput(1000m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "g"));

        form.ErrorMessage.Should().StartWith("Flour was read again while the question was open");
        (form.StandardUnit!.Abbreviation, form.PurchasingFactor, form.ReorderPoint, form.StandardUnitConversion).Should().Be(("kg", (decimal?)25m, (decimal?)30m, (decimal?)null));
    });

    [Test]
    public Task One_of_the_items_own_units_suggests_its_conversion() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        decimal? suggested = null;
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            suggested = q.Input.Suggested;
            q.SetOutput(null);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "sk"));

        suggested.Should().Be(0.04m, "a sack is 25 kg");
    });

    [Test]
    public Task A_new_item_takes_its_unit_without_asking() => UiThread.RunAsync(async () =>
    {
        var (services, _) = await WorldAsync();
        using var __ = services;
        using var view = await LoadedAsync(services);
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;
        await form.WhenIdleAsync();
        form.AskStandardUnitConversion.RegisterHandler(_ => throw new InvalidOperationException("A new item has nothing to convert."));

        await form.PickStandardUnitAsync(UnitIn(view, "kg"));
        await form.PickStandardUnitAsync(UnitIn(view, "g"));

        (form.StandardUnit!.Abbreviation, form.ErrorMessage, form.StandardUnitConversion).Should().Be(("g", (string?)null, (decimal?)null));
    });

    [Test]
    public Task One_of_a_new_unit_weighs_what_one_of_a_weight_does_and_its_dimensions_go_until_the_saved_unit_s_come_back() => UiThread.RunAsync(async () =>
    {
        var (services, flour) = await WorldAsync();
        using var _ = services;
        var saved = await UseCase<IItemQueries>(services).GetAsync(flour, Cancellation);
        var measured = new ItemMeasurements { Length = 30m, LengthUnit = LengthUnit.Centimeter };
        await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(saved with { Measurements = measured }, saved.UpdatedAt), Cancellation);
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        StandardUnitQuestion? asked = null;
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            asked = q.Input;
            q.SetOutput(q.Input.To.Abbreviation == "sk" ? 0.04m : 1000m);
        });

        await form.PickStandardUnitAsync(UnitIn(view, "sk"));

        (asked!.NetWeight, asked.ClearsDimensions, asked.NetWeightAfter(0.04m)).Should().Be((((decimal, WeightUnit)?)(1m, WeightUnit.Kilogram), true, ((decimal, WeightUnit)?)(25m, WeightUnit.Kilogram)));
        form.Measurements.Should().Be(new ItemMeasurements { NetWeight = 25m, NetWeightUnit = WeightUnit.Kilogram }, "a sack of 25 kg weighs 25 kg; its length was of one kg");

        await form.PickStandardUnitAsync(UnitIn(view, "g"));
        (asked.ToIsWeight, form.Measurements).Should().Be((true, ItemMeasurements.None), "a gram is kept by weight");

        await form.PickStandardUnitAsync(UnitIn(view, "kg"));
        (form.Measurements, form.HasUnsavedChanges).Should().Be((measured, false), "the saved unit's own, back");
    });

    [Test]
    public Task A_net_weight_typed_for_one_of_the_saved_unit_is_worked_out_for_one_of_the_new() => UiThread.RunAsync(async () =>
    {
        var (services, _) = await WorldAsync();
        using var __ = services;
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "tin", "tn"), new UnitOfMeasureDetail(0, "case", "cs")], [], []), Cancellation);
        var milk = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(new(
            0, "M1", "Milk", null, null, await UnitAsync(services, "tn"), null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, [],
            new ItemMeasurements { NetWeight = 370m, NetWeightUnit = WeightUnit.Gram, Height = 10m, HeightUnit = LengthUnit.Centimeter }), null), Cancellation);
        using var view = await OpenedAsync(services, milk);
        var form = view.Form!;
        form.AskStandardUnitConversion.RegisterHandler(q => q.SetOutput(0.05m));

        await form.PickStandardUnitAsync(UnitIn(view, "cs"));

        form.Measurements.Should().Be(new ItemMeasurements { NetWeight = 7400m, NetWeightUnit = WeightUnit.Gram }, "a case of 20 tins of 370 g");
    });

    private static UnitOfMeasureDetail UnitIn(ItemsState view, string abbreviation) => view.Choices.Units.Single(u => u.Abbreviation == abbreviation);

    private static async Task<int> UnitAsync(ServiceProvider services, string abbreviation) =>
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == abbreviation).Id;

    private static async Task<int> MillsAsync(ServiceProvider services) => (await UseCase<ISupplierEditor>(services).ListAsync(Cancellation)).Single().Id;

    private static async Task<ItemsState> OpenedAsync(ServiceProvider services, int id)
    {
        var view = await LoadedAsync(services);
        view.OpenRecord(id);
        await view.Form!.WhenIdleAsync();
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
        return view;
    }

    private static async Task<ItemsState> LoadedAsync(ServiceProvider services)
    {
        var view = new ItemsState(
            UseCase<IItemQueries>(services), UseCase<IItemEditor>(services), UseCase<ICategoryEditor>(services), UseCase<IStockQueries>(services), new InMemoryViewStateStore(),
            new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    // Kilograms, grams and sacks, Mills Co, and Flour in kilograms, bought by the 25 kg sack, reordered at 20 kg.
    private async Task<(ServiceProvider Services, int Flour)> WorldAsync()
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights:
            [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Receiving, edit: true)]));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(
            new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "gram", "g"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, await UnitAsync(services, "kg"), await UnitAsync(services, "sk"), 25m, null, null, 20m, null, null, null, null, string.Empty, false, null, null, true, null, null, []), null),
            Cancellation);
        return (services, flour);
    }
}
