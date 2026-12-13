using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Mms;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Mms;

namespace TinapayanRMS.Presentation.Tests.Mms;

/// <summary>Raw Materials and TinapayanMMS (docs/adr/0029), stood in for by FakeMms: matching a price, adding one, and prices looked over and taken.</summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class MmsStatesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly MmsMatch Swan = new(5, FakeMms.Mill, "Flour, Swan · Mill", "kg", 1000m, true);
    private readonly FakeMms _mms = new();

    private static ILogger Logger => new LoggerConfiguration().CreateLogger();

    private MmsPrices UseCase => new(
        _mms, new RawMaterialRepository(CreateDbContextFactory()), new RawMaterialBrandPriceRepository(CreateDbContextFactory()), new SupplierRepository(CreateDbContextFactory()));

    private async Task<int> SaveFlourAsync(params BrandPriceEntry[] prices)
    {
        await using var dbContext = CreateDbContext();
        var category = new RawMaterialCategory { Name = "Dry goods" };
        dbContext.RawMaterialCategories.Add(category);
        await dbContext.SaveChangesAsync(Cancellation);
        return await new RawMaterialRepository(CreateDbContextFactory()).SaveAsync(new RawMaterial { Name = "Flour", CategoryId = category.Id }, prices, null, Cancellation);
    }

    private async Task<RawMaterialsState> OpenedAsync(int id)
    {
        var view = RawMaterialsViews.Create(CreateDbContextFactory());
        await view.LoadCommand.ExecuteAsync();
        view.OpenRecord(id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingName == "Flour", () => view.Form!.EditingName);
        return view;
    }

    [Test]
    public Task A_price_is_matched_takes_MMSs_with_VAT_is_undone_and_is_saved_with_its_match() => UiThread.RunAsync(async () =>
    {
        var bag = await GetOrCreateUnitOfMeasureAsync("bag", "bag");
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var id = await SaveFlourAsync(new BrandPriceEntry(null, "Swan", bag, 25m, kilogram, 1180m));
        _mms.Sells(5, "Flour, Swan", 1100m);
        _mms.Sells(6, "Sugar", 2000m);
        var view = await OpenedAsync(id);
        var row = view.Form!.PurchaseCost.BrandPriceRows.Single();
        var match = new MmsMatchState(UseCase, Logger);

        await match.OpenAsync(view.Form.PurchaseCost, row);
        match.Search = "swan mill";
        match.Picked = match.Choices.Single();
        (match.IsUnitSizeKnown, match.UnitSize, match.PriceText).Should().Be((true, 1000m, "0.0493 a g, with VAT"));
        await match.MatchCommand.ExecuteAsync();

        (match.IsOpen, row.Mms, row.Price).Should().Be((false, Swan, 1232m));
        await view.Form.UndoCommand.ExecuteAsync();
        view.Form.PurchaseCost.BrandPriceRows.Single().Mms.Should().BeNull();
        view.Form.PurchaseCost.BrandPriceRows.Single().Price.Should().Be(1180m);
        await view.Form.RedoCommand.ExecuteAsync();
        await view.Form.SaveCommand.ExecuteAsync();

        view.Form.ErrorMessage.Should().BeNull();
        var saved = (await CreateBrandPriceRepository().GetForRawMaterialAsync(id, Cancellation)).Single();
        (MmsMatch.Of(saved), saved.Price).Should().Be((Swan, 1232m));
        await match.OpenAsync(view.Form.PurchaseCost, view.Form.PurchaseCost.BrandPriceRows.Single());
        match.Picked!.Item.Name.Should().Be("Flour, Swan");
        await match.UnmatchCommand.ExecuteAsync();
        (view.Form.PurchaseCost.BrandPriceRows.Single().Mms, view.Form.PurchaseCost.BrandPriceRows.Single().Price).Should().Be((null, 1232m), "its price stays");
    });

    [Test]
    public Task A_new_price_is_filled_in_from_an_item_its_supplier_asked_about_and_a_pack_unknown_here_priced_by_the_kilogram() => UiThread.RunAsync(async () =>
    {
        await GetOrCreateUnitOfMeasureAsync("bag", "bag");
        await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var view = await OpenedAsync(await SaveFlourAsync());
        _mms.Sells(5, "Flour, Swan", 1100m);
        _mms.Sells(6, "Flour, Family", 1000m, pack: "sack", packFactor: 50m);
        using var asked = view.Suppliers.PromptForNew.RegisterHandler(context => context.SetOutput(context.Input));
        var match = new MmsMatchState(UseCase, Logger);

        await match.OpenAsync(view.Form!.PurchaseCost, null);
        match.Picked = match.Choices.Single(c => c.Item.Id == 5);
        await match.MatchCommand.ExecuteAsync();
        await match.OpenAsync(view.Form.PurchaseCost, null);
        match.Picked = match.Choices.Single(c => c.Item.Id == 6);
        match.TakesPrice = false;
        await match.MatchCommand.ExecuteAsync();

        var rows = view.Form.PurchaseCost.BrandPriceRows;
        rows.Select(r => (view.Suppliers.NameOf(r.SupplierId), r.Brand, r.Quantity, r.Price)).Should().Equal(
            [("Mill", "Flour, Swan", 25000m, 1232m), ("Mill", "Flour, Family", 1000m, null)], "the second doesn't take its price, so it's typed");
    });

    [Test]
    public Task An_item_counted_by_the_tray_asks_how_much_one_is_and_remembers_what_the_row_says() => UiThread.RunAsync(async () =>
    {
        var tray = await GetOrCreateUnitOfMeasureAsync("tray", "tray");
        var view = await OpenedAsync(await SaveFlourAsync(new BrandPriceEntry(null, "Farm", tray, 1500m, null, 235m)));
        _mms.Sells(8, "Eggs", 200m, unit: "tray", pack: "tray", packFactor: 1m);
        var match = new MmsMatchState(UseCase, Logger);

        await match.OpenAsync(view.Form!.PurchaseCost, view.Form.PurchaseCost.BrandPriceRows.Single());
        match.Picked = match.Choices.Single();
        (match.IsUnitSizeKnown, match.UnitSize).Should().Be((false, 1500m));
        await match.OpenAsync(view.Form.PurchaseCost, null);
        match.Picked = match.Choices.Single();
        (match.UnitSize, match.MatchCommand.CanExecute()).Should().Be((null, false));
    });

    [Test]
    public Task A_tin_weighed_in_TinapayanMMS_isnt_asked_about_and_its_case_is_filled_in_by_weight() => UiThread.RunAsync(async () =>
    {
        await GetOrCreateUnitOfMeasureAsync("case", "cs");
        await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var view = await OpenedAsync(await SaveFlourAsync());
        _mms.Sells(8, "Milk", 4800m, unit: "tin", pack: "case", packFactor: 48m, weighs: new(360m, "g"));
        _mms.Sells(9, "Peaches", 4800m, unit: "tin", pack: "case", packFactor: 48m);
        using var asked = view.Suppliers.PromptForNew.RegisterHandler(context => context.SetOutput(context.Input));
        var match = new MmsMatchState(UseCase, Logger);

        await match.OpenAsync(view.Form!.PurchaseCost, null);
        match.Picked = match.Choices.Single(c => c.Item.Id == 9);
        (match.IsUnitSizeKnown, match.UnitSize, match.UnitSizeText, match.PriceText).Should().Be((false, null, "TinapayanMMS doesn't say how much one tin is: type it.", ""), "it has a price, just not by weight yet");
        match.Picked = match.Choices.Single(c => c.Item.Id == 8);
        (match.IsUnitSizeKnown, match.UnitSize, match.UnitSizeText).Should().Be((true, 360m, "Its net weight in TinapayanMMS."));
        await match.MatchCommand.ExecuteAsync();

        var row = view.Form.PurchaseCost.BrandPriceRows.Single();
        (row.Quantity, row.Price, row.Mms!.UnitSize).Should().Be((17280m, 5376m, 360m));
        (row.ContentsQuantity, row.ContentsUnitKey).Should().Be((17280m, PurchaseUnitChoice.BaseUnitKey), "17.28 kg would show as 17.3");
    });

    [Test]
    public Task A_tin_that_weighs_otherwise_in_TinapayanMMS_now_says_so_and_its_contents_follow_once_accepted() => UiThread.RunAsync(async () =>
    {
        var tin = await GetOrCreateUnitOfMeasureAsync("tin", "tin");
        var typed = new MmsMatch(8, FakeMms.Mill, "Milk · Mill", "tin", 360m, true);
        var id = await SaveFlourAsync(new BrandPriceEntry(null, "Alaska", tin, 360m, null, 56m, typed));
        _mms.Sells(8, "Milk", 50m, unit: "tin", pack: "tin", packFactor: 1m);
        var view = await OpenedAsync(id);
        var prices = new MmsPricesState(UseCase, view, Logger);
        await prices.OpenCommand.ExecuteAsync();
        prices.Rows.Should().BeEmpty("nobody weighed it there, so what was typed here stands");

        _mms.Sells(8, "Milk", 50m, unit: "tin", pack: "tin", packFactor: 1m, weighs: new(0.4m, "kg"));
        await prices.OpenCommand.ExecuteAsync();
        (prices.Rows.Single().Change.After, prices.Rows.Single().Change.SizeNote).Should().Be((56m, "One tin is 400 g in TinapayanMMS now, not 360: the Contents here become 400 g."), "a tin still costs what it did");
        prices.Rows.Single().ChangeText.Should().Be("None");
        await prices.AcceptCommand.ExecuteAsync();

        prices.ErrorMessage.Should().BeNull();
        var saved = (await CreateBrandPriceRepository().GetForRawMaterialAsync(id, Cancellation)).Single();
        (MmsMatch.Of(saved), saved.Price, saved.ContentsQuantity).Should().Be((typed with { UnitSize = 400m }, 56m, 400m));
        prices.Rows.Should().BeEmpty();
    });

    [Test]
    public Task A_price_of_another_pack_or_with_its_contents_put_right_already_keeps_them() => UiThread.RunAsync(async () =>
    {
        var tin = await GetOrCreateUnitOfMeasureAsync("tin", "tin");
        var @case = await GetOrCreateUnitOfMeasureAsync("case", "cs");
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var milk = new MmsMatch(8, FakeMms.Mill, "Milk · Mill", "tin", 360m, true);
        var view = await OpenedAsync(await SaveFlourAsync(
            new BrandPriceEntry(null, "A", tin, 400m, null, 56m, milk), new BrandPriceEntry(null, "B", kilogram, 1m, kilogram, 155.5556m, milk), new BrandPriceEntry(null, "C", @case, 17.28m, kilogram, 2688m, milk)));
        _mms.Sells(8, "Milk", 2400m, unit: "tin", pack: "case", packFactor: 48m, weighs: new(400m, "g"));
        var prices = new MmsPricesState(UseCase, view, Logger);

        await prices.OpenCommand.ExecuteAsync();

        prices.Rows.Select(r => (r.Change.Brand, r.Change.After, r.Change.Contents, r.Change.SizeNote)).Should().Equal(
            ("A", 56m, null, "One tin is 400 g in TinapayanMMS now, not 360."), ("B", 140m, null, "One tin is 400 g in TinapayanMMS now, not 360."),
            ("C", 2688m, 19.2m, "One tin is 400 g in TinapayanMMS now, not 360: the Contents here become 19.2 kg."));
    });

    [Test]
    public Task A_row_whose_tin_holds_another_amount_than_one_there_is_told_before_its_matched() => UiThread.RunAsync(async () =>
    {
        var tin = await GetOrCreateUnitOfMeasureAsync("tin", "tin");
        var view = await OpenedAsync(await SaveFlourAsync(new BrandPriceEntry(null, "Alaska", tin, 360m, null, 56m)));
        _mms.Sells(8, "Milk", 50m, unit: "tin", pack: "tin", packFactor: 1m, weighs: new(400m, "g"));
        _mms.Sells(9, "Milk, small", 50m, unit: "tin", pack: "tin", packFactor: 1m, weighs: new(360m, "g"));
        var match = new MmsMatchState(UseCase, Logger);

        await match.OpenAsync(view.Form!.PurchaseCost, view.Form.PurchaseCost.BrandPriceRows.Single());
        match.Picked = match.Choices.Single(c => c.Item.Id == 8);
        match.UnitSizeText.Should().Be("Its net weight in TinapayanMMS. But this price's tin holds 360 g here, not 400: if that's out of date, close this and change its Contents first.");
        match.Picked = match.Choices.Single(c => c.Item.Id == 9);
        match.UnitSizeText.Should().Be("Its net weight in TinapayanMMS.");
    });

    [Test]
    public Task MMS_being_off_is_said_in_the_dialog_and_nothing_is_changed() => UiThread.RunAsync(async () =>
    {
        var view = await OpenedAsync(await SaveFlourAsync(BrandPriceEntry.PerBaseUnit("Swan", 0.05m)));
        _mms.Trouble = new MmsUnavailableException("MMS Server is off.");
        var match = new MmsMatchState(UseCase, Logger);

        await match.OpenAsync(view.Form!.PurchaseCost, view.Form.PurchaseCost.BrandPriceRows.Single());

        (match.IsOpen, match.ErrorMessage, match.MatchCommand.CanExecute()).Should().Be((true, "MMS Server is off.", false));
        view.Form.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task Changed_prices_are_looked_over_and_only_those_ticked_are_taken() => UiThread.RunAsync(async () =>
    {
        var bag = await GetOrCreateUnitOfMeasureAsync("bag", "bag");
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var id = await SaveFlourAsync(
            new BrandPriceEntry(null, "Swan", bag, 25m, kilogram, 1232m, Swan), new BrandPriceEntry(null, "Family", bag, 25m, kilogram, 1000m, Swan with { ItemId = 6, Name = "Flour, Family · Mill" }),
            new BrandPriceEntry(null, "Queen", bag, 25m, kilogram, 900m, Swan with { ItemId = 7, TakesPrice = false }), new BrandPriceEntry(null, "Old", bag, 25m, kilogram, 800m, Swan with { ItemId = 9, Name = "Flour, Old · Mill" }));
        _mms.Sells(5, "Flour, Swan", 1200m);
        _mms.Sells(6, "Flour, Family", 1000m);
        _mms.Sells(7, "Flour, Queen", 5000m);
        var view = await OpenedAsync(id);
        var prices = new MmsPricesState(UseCase, view, Logger);

        await prices.CountAsync();
        prices.Rows.Count.Should().Be(2);
        await prices.OpenCommand.ExecuteAsync();
        prices.Rows.Select(r => (r.Change.Brand, r.Change.Pack, r.Change.Before, r.Change.After, r.ChangeText, r.SinceText)).Should().Equal(
            ("Family", "bag of 25 kg", 1000m, 1120m, "+12.0%", "12 Dec 2026"), ("Swan", "bag of 25 kg", 1232m, 1344m, "+9.1%", "12 Dec 2026"));
        prices.Unpriced.Should().Equal("Flour: Flour, Old · Mill isn't in use in TinapayanMMS any more.");
        prices.Rows[0].IsTicked = false;
        await prices.AcceptCommand.ExecuteAsync();

        (prices.ErrorMessage, prices.SuccessMessage).Should().Be((null, "Flour's new price was taken from TinapayanMMS."));
        prices.Rows.Select(r => (r.Change.Brand, r.IsTicked)).Should().Equal(("Family", false));
        await Settle.UntilAsync(view.Form!, () => view.Form!.PurchaseCost.BrandPriceRows is [{ Price: 1344m }, ..], () => $"price={view.Form!.PurchaseCost.BrandPriceRows[0].Price}");
        view.Form!.PurchaseCost.BrandPriceRows.Select(r => r.Price).Should().Equal([1344m, 1000m, 900m, 800m], "the form open on it shows the new price");
        view.Form.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task An_answer_to_a_dialog_closed_before_it_came_isnt_put_on_the_next_row() => UiThread.RunAsync(async () =>
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var view = await OpenedAsync(await SaveFlourAsync(new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 40m, Swan), new BrandPriceEntry(null, "Family", kilogram, 1m, kilogram, 41m)));
        _mms.Sells(5, "Flour, Swan", 1200m);
        var rows = view.Form!.PurchaseCost.BrandPriceRows;
        var match = new MmsMatchState(UseCase, Logger);
        var slow = new TaskCompletionSource();
        _mms.Waits = slow.Task;

        var first = match.OpenAsync(view.Form.PurchaseCost, rows[0]);
        match.Close();
        await match.OpenAsync(view.Form.PurchaseCost, rows[1]);
        slow.SetResult();
        await first;

        (match.Picked, match.MatchCommand.CanExecute(), match.Choices.Count).Should().Be((null, false, 1));
    });

    [Test]
    public Task A_row_read_again_since_the_dialog_opened_is_said_not_lost() => UiThread.RunAsync(async () =>
    {
        var view = await OpenedAsync(await SaveFlourAsync(BrandPriceEntry.PerBaseUnit("Swan", 0.05m)));
        _mms.Sells(5, "Flour, Swan", 1200m);
        var cost = view.Form!.PurchaseCost;
        var match = new MmsMatchState(UseCase, Logger);
        await match.OpenAsync(cost, cost.BrandPriceRows.Single());
        match.Picked = match.Choices.Single();

        cost.RestoreBrandPrices(cost.CaptureBrandPrices());
        await match.MatchCommand.ExecuteAsync();

        (match.IsOpen, match.ErrorMessage?.StartsWith("These prices were read again", StringComparison.Ordinal)).Should().Be((true, true));
        cost.BrandPriceRows.Single().Mms.Should().BeNull();
    });

    [Test]
    public Task A_size_that_converts_is_worked_out_again_and_an_item_counted_in_another_unit_now_isnt_priced() => UiThread.RunAsync(async () =>
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var view = await OpenedAsync(await SaveFlourAsync(new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 40m, Swan)));
        _mms.Sells(5, "Flour, Swan", 0.05m, unit: "g", pack: "g", packFactor: 1m);
        var match = new MmsMatchState(UseCase, Logger);
        var prices = new MmsPricesState(UseCase, view, Logger);

        await prices.OpenCommand.ExecuteAsync();
        (prices.Rows.Count, prices.Unpriced.Single()).Should().Be((0, "Flour: Flour, Swan · Mill is counted in g in TinapayanMMS now, not kg. Match it again."));
        await match.OpenAsync(view.Form!.PurchaseCost, view.Form.PurchaseCost.BrandPriceRows.Single());

        (match.IsUnitSizeKnown, match.UnitSize).Should().Be((true, 1m));
    });

    [Test]
    public Task A_new_materials_base_unit_changed_under_a_match_changes_its_size_with_it() => UiThread.RunAsync(async () =>
    {
        await GetOrCreateUnitOfMeasureAsync("millimeter", "mm");
        await GetOrCreateUnitOfMeasureAsync("centimeter", "cm");
        await GetOrCreateUnitOfMeasureAsync("piece", "pc");
        _mms.Sells(5, "Ribbon", 50m, unit: "m", pack: "roll", packFactor: 100m);
        var view = RawMaterialsViews.Create(CreateDbContextFactory());
        await view.LoadCommand.ExecuteAsync();
        var draft = view.Form!.Draft;
        draft.ChangeType(Domain.Enums.RawMaterialType.Packaging);
        draft.ChangeBaseUnit(view.UnitsOfMeasure.Single(u => u.Abbreviation == "mm"));
        var match = new MmsMatchState(UseCase, Logger);
        using var asked = view.Suppliers.PromptForNew.RegisterHandler(context => context.SetOutput(null));
        await match.OpenAsync(view.Form.PurchaseCost, null);
        match.Picked = match.Choices.Single();
        await match.MatchCommand.ExecuteAsync();
        view.Form.PurchaseCost.BrandPriceRows.Single().Mms!.UnitSize.Should().Be(1000m);

        draft.ChangeBaseUnit(view.UnitsOfMeasure.Single(u => u.Abbreviation == "cm"));
        view.Form.PurchaseCost.BrandPriceRows.Single().Mms!.UnitSize.Should().Be(100m);
        draft.ChangeBaseUnit(view.UnitsOfMeasure.Single(u => u.Abbreviation == "pc"));
        view.Form.PurchaseCost.BrandPriceRows.Single().Mms.Should().BeNull("a metre isn't so many pieces");
    });

    [Test]
    public Task Prices_taken_are_said_to_be_though_MMS_goes_off_just_after() => UiThread.RunAsync(async () =>
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var view = await OpenedAsync(await SaveFlourAsync(new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 40m, Swan)));
        _mms.Sells(5, "Flour, Swan", 1200m);
        var prices = new MmsPricesState(UseCase, view, Logger);
        await prices.OpenCommand.ExecuteAsync();
        _mms.Trouble = new MmsUnavailableException("MMS Server is off.");

        await prices.AcceptCommand.ExecuteAsync();

        (prices.ErrorMessage, prices.SuccessMessage, prices.Rows.Count, prices.IsOpen).Should().Be((null, "Flour's new price was taken from TinapayanMMS.", 0, false));
    });

    [Test]
    public Task One_left_out_stays_so_though_its_material_was_saved_meanwhile_and_a_price_a_gram_shows_its_change() => UiThread.RunAsync(async () =>
    {
        var id = await SaveFlourAsync(BrandPriceEntry.PerBaseUnit("Swan", 0.0510m) with { Mms = Swan });
        _mms.Sells(5, "Flour, Swan", 1180m);
        var view = await OpenedAsync(id);
        var prices = new MmsPricesState(UseCase, view, Logger);
        await prices.OpenCommand.ExecuteAsync();
        (prices.Rows.Single().BeforeText, prices.Rows.Single().AfterText).Should().Be(("0.051", "0.0529"));
        prices.Rows.Single().IsTicked = false;

        await CreateBrandPriceRepository().SetAsync(id, await CreateBrandPriceRepository().GetForRawMaterialAsync(id, Cancellation), Cancellation);
        await prices.OpenCommand.ExecuteAsync();

        prices.Rows.Single().IsTicked.Should().BeFalse();
    });

    [Test]
    public Task A_material_with_unsaved_changes_isnt_taken_over() => UiThread.RunAsync(async () =>
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var view = await OpenedAsync(await SaveFlourAsync(new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 40m, Swan)));
        _mms.Sells(5, "Flour, Swan", 1200m);
        view.Form!.PurchaseCost.BrandPriceRows.Single().Brand = "Swan Gold";
        var prices = new MmsPricesState(UseCase, view, Logger);

        await prices.OpenCommand.ExecuteAsync();

        (prices.Rows.Single().IsBeingEdited, prices.Rows.Single().IsTicked, prices.AcceptCommand.CanExecute()).Should().Be((true, false, false));
    });

    [Test]
    public Task With_no_price_taking_MMSs_or_no_connection_MMS_is_never_asked() => UiThread.RunAsync(async () =>
    {
        var view = await OpenedAsync(await SaveFlourAsync(BrandPriceEntry.PerBaseUnit("Swan", 0.05m)));
        var prices = new MmsPricesState(UseCase, view, Logger);

        await prices.CountAsync();
        _mms.IsOn = false;
        await prices.CountAsync();

        (prices.Rows.Count, _mms.TimesAsked, prices.IsOn).Should().Be((0, 0, false));
    });

    [Test]
    public Task Settings_keeps_the_address_and_key_and_a_new_address_forgets_the_certificate() => UiThread.RunAsync(async () =>
    {
        var viewState = new InMemoryViewStateStore();
        new MmsSettings("https://office-pc:5292", "old", "AB").WriteTo(viewState);
        var settings = new MmsServerState(viewState, UseCase, Logger);
        await settings.LoadCommand.ExecuteAsync();
        (settings.Address, settings.Key) = (" https://new-pc:5292 ", " s3cret ");
        _mms.Trouble = new UntrustedMmsException("CD", changed: false);

        await settings.SaveAndTestCommand.ExecuteAsync();

        (settings.Shown?.Fingerprint, MmsSettings.ReadFrom(viewState)).Should().Be(("CD", new MmsSettings("https://new-pc:5292", "s3cret")));
        _mms.Trouble = null;
        await settings.TrustCommand.ExecuteAsync();
        MmsSettings.ReadFrom(viewState).Fingerprint.Should().Be("CD");
        settings.SuccessMessage.Should().StartWith("Saved. TinapayanMMS 1.0.99 answered.");
    });
}
