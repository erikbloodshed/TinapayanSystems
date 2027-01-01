using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.Presentation.Tests.Items;

/// <summary>
/// An item's unit pickers (ItemForm's UnitPicker): a unit typed that the business doesn't keep yet is offered as a new one,
/// as the Category picker offers a category.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemFormUnitPickerTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_unit_typed_that_the_business_doesnt_keep_is_added_and_picked() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        var asked = new List<string>();
        form.PromptForNewUnit.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(new UnitOfMeasureDetail(0, "pail", "pl"));
        });

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "pail");

        asked.Should().Equal("pail");
        form.StandardUnit!.Should().BeEquivalentTo(new { Name = "pail", Abbreviation = "pl" });
        form.SuccessMessage.Should().Be("The unit pl was added.");
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Select(u => u.Abbreviation).Should().Contain("pl");
        view.Choices.Units.Select(u => u.Abbreviation).Should().Contain("pl", "the view is read again, so every picker lists it");
    });

    [Test]
    public Task A_cancelled_prompt_puts_back_the_unit_the_picker_had() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        await form.StandardUnitPicker.PickAsync(UnitIn(view, "kg"));
        form.PromptForNewUnit.RegisterHandler(q => q.SetOutput(null));

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "pail");

        form.StandardUnit!.Abbreviation.Should().Be("kg");
        form.StandardUnitSearchText.Should().Be("kg", "the picker shows the unit it holds again");
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Should().HaveCount(2, "nothing was added");
    });

    [Test]
    public Task A_unit_typed_by_its_abbreviation_is_picked_without_asking() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        form.PromptForNewUnit.RegisterHandler(q => throw new InvalidOperationException("a unit the business keeps is picked, not offered"));

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "SK");

        form.StandardUnit!.Name.Should().Be("sack");
    });

    [Test]
    public Task A_unit_refused_puts_back_the_unit_the_picker_had_and_says_why() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        await form.StandardUnitPicker.PickAsync(UnitIn(view, "kg"));
        form.PromptForNewUnit.RegisterHandler(q => q.SetOutput(new UnitOfMeasureDetail(0, "pail", "sk")));

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "pail");

        form.ErrorMessage.Should().Contain("abbreviated 'sk'");
        form.StandardUnit!.Abbreviation.Should().Be("kg");
    });

    [Test]
    public Task A_new_unit_is_offered_by_the_Purchasing_and_Issuing_pickers_too_which_can_be_left_empty() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        form.PromptForNewUnit.RegisterHandler(q => q.SetOutput(new UnitOfMeasureDetail(0, "pail", "pl")));

        await TypeAsync(form.PurchasingUnitPicker, text => form.PurchasingUnitSearchText = text, "pail");
        await form.IssuingUnitPicker.PickAsync(UnitIn(view, "sk"));
        await TypeAsync(form.IssuingUnitPicker, text => form.IssuingUnitSearchText = text, string.Empty);

        form.PurchasingUnit!.Abbreviation.Should().Be("pl");
        form.IssuingUnit.Should().BeNull("a picker that may be empty is left empty");
    });

    [Test]
    public Task A_unit_added_without_the_right_to_change_Settings_leaves_the_picker_as_it_was() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Items, edit: true)]));
        using var view = await LoadedAsync(clerk);
        var form = view.Form!;
        form.PromptForNewUnit.RegisterHandler(q => q.SetOutput(new UnitOfMeasureDetail(0, "pail", "pl")));

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "pail");

        form.ErrorMessage.Should().NotBeNull();
        form.StandardUnit.Should().BeNull("nothing was picked, and nothing added");
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Select(u => u.Abbreviation).Should().NotContain("pl");
    });

    [Test]
    public Task A_unit_added_for_a_saved_items_Standard_Unit_is_asked_for_its_conversion() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        var flour = await SaveFlourAsync(services);
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        form.PromptForNewUnit.RegisterHandler(q => q.SetOutput(new UnitOfMeasureDetail(0, "pail", "pl")));
        var asked = new List<StandardUnitQuestion>();
        form.AskStandardUnitConversion.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(0.25m);
        });

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "pail");

        asked.Single().To.Abbreviation.Should().Be("pl", "the unit added is the one the conversion is asked about");
        (form.StandardUnit!.Abbreviation, form.StandardUnitConversion).Should().Be(("pl", (decimal?)0.25m));
    });

    [Test]
    public Task A_unit_added_whose_conversion_is_cancelled_is_kept_in_Settings_and_said_nothing_of() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        var flour = await SaveFlourAsync(services);
        using var view = await OpenedAsync(services, flour);
        var form = view.Form!;
        form.PromptForNewUnit.RegisterHandler(q => q.SetOutput(new UnitOfMeasureDetail(0, "pail", "pl")));
        form.AskStandardUnitConversion.RegisterHandler(q => q.SetOutput(null));

        await TypeAsync(form.StandardUnitPicker, text => form.StandardUnitSearchText = text, "pail");

        (form.StandardUnit!.Abbreviation, form.SuccessMessage).Should().Be(("kg", (string?)null), "the pick did not take, so nothing is said of it");
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Select(u => u.Abbreviation).Should().Contain("pl", "the unit itself is kept");
    });

    // The picker typed into and left, as the window drives it: it takes the cursor, a unit it doesn't list is typed, Tab
    // answers no pick, and leaving settles what was typed.
    private static async Task TypeAsync(UnitPicker picker, Action<string> typed, string text)
    {
        picker.Begin();
        typed(text);
        await picker.PickAsync(null);
        await picker.CommitAsync();
    }

    private static UnitOfMeasureDetail UnitIn(ItemsState view, string abbreviation) => view.Choices.Units.Single(u => u.Abbreviation == abbreviation);

    private static async Task<ItemsState> OpenedAsync(ServiceProvider services, int id)
    {
        var view = await LoadedAsync(services);
        view.OpenRecord(id);
        await view.Form!.WhenIdleAsync();
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
        return view;
    }

    // Flour, counted in kilograms.
    private static async Task<int> SaveFlourAsync(ServiceProvider services)
    {
        var kg = (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "kg").Id;
        return await UseCase<IItemEditor>(services).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []), null),
            Cancellation);
    }

    private static async Task<ItemsState> LoadedAsync(ServiceProvider services)
    {
        var view = new ItemsState(
            UseCase<IItemQueries>(services), UseCase<IItemEditor>(services), new ItemLookupEditors(UseCase<ICategoryEditor>(services), UseCase<IUnitOfMeasureEditor>(services)),
            UseCase<IStockQueries>(services), new InMemoryViewStateStore(), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    // Kilograms and sacks, and a keeper who may change Settings, so a new unit can be added from an item's form.
    private async Task<ServiceProvider> WorldAsync()
    {
        var services = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true)]));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(
            new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        return services;
    }

    [Test]
    public Task The_counting_unit_is_one_of_the_item_s_others_and_follows_the_one_in_its_place() => UiThread.RunAsync(async () =>
    {
        using var services = await WorldAsync();
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "case", "cs")], [], []), Cancellation);
        using var view = await LoadedAsync(services);
        var form = view.Form!;
        form.StandardUnit = UnitIn(view, "kg");
        form.CountingUnits.Should().BeEmpty();

        form.PurchasingUnit = UnitIn(view, "sk");
        form.CountingUnits.Select(u => u.Abbreviation).Should().Equal("sk");
        form.CountingUnit.Should().BeNull("it is counted in its standard unit until one is picked");
        form.CountingUnit = UnitIn(view, "sk");
        form.CountsIn.Should().Be(CountedIn.PurchasingUnit);

        form.PurchasingUnit = UnitIn(view, "cs");
        form.CountingUnit!.Abbreviation.Should().Be("cs", "another purchasing unit is counted in too");
        form.PurchasingUnit = null;
        form.CountingUnit.Should().BeNull();
        form.CountingUnit = null;
        form.CountsIn.Should().Be(CountedIn.StandardUnit);

        (form.Name, form.IssuingUnit, form.IssuingFactor) = ("Flour", UnitIn(view, "sk"), 25m);
        form.CountingUnit = form.IssuingUnit;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (form.CountingUnit!.Abbreviation, form.HasUnsavedChanges).Should().Be(("sk", false));
        (await UseCase<IItemQueries>(services).GetAsync(form.EditingId, Cancellation)).CountsIn.Should().Be(CountedIn.IssuingUnit);
    });
}
