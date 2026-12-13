using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Batches;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Batches;

/// <summary>
/// The Batches screen's Worked Out tab against a real database, RMS stood in for: the batches the production products
/// make, one laid out in its kits as the Mixes screen divides the mix, add-ins included, for the batches typed, and its
/// kit sheet asked for.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class BatchesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 101, Water = 102, UbeFlavour = 103;
    private const int SweetDough = 10, UbeFilling = 20;
    private static readonly DateTime Now = new(2026, 12, 7, 6, 0, 0);

    private readonly FakeRmsRecipeSource _rms = new();
    private ComponentGroup _wet = null!;

    [Test]
    public Task The_batches_are_the_production_products_mixes_with_their_add_ins_and_the_first_is_laid_out() => UiThread.RunAsync(async () =>
    {
        var state = await ShopStateAsync();

        state.ErrorMessage.Should().BeNull();
        state.Rows.Select(b => (b.Name, string.Join(", ", b.Products))).Should().Equal(
            ("Sweet Dough", "Plain Roll"),
            ("Sweet Dough + Ube Flavour", "Ube Bun, Ube Roll"),
            ("Ube Filling", "Ube Tart"));
        state.Selected!.Name.Should().Be("Sweet Dough");
        state.Caption.Should().Be("Dough · 1,000 g a batch · Made for Plain Roll");
        state.Kits.Select(k => k.Title).Should().Equal("Main · 600 g", "Wet · 400 g");
    });

    [Test]
    public Task A_picked_batch_is_laid_out_for_the_batches_typed_its_add_in_in_the_group_the_Mixes_screen_put_it() => UiThread.RunAsync(async () =>
    {
        var state = await ShopStateAsync();

        state.Pick(state.Rows[1]);
        state.BatchCount = 2.5m;

        state.Kits.Select(k => (k.Title, string.Join(", ", k.Lines.Select(l => $"{l.Ingredient} {l.Grams:0.#}")))).Should().Equal(
            ("Main · 1,500 g", "Flour 1500"),
            ("Wet · 1,125 g", "Water 1000, Ube Flavour 125"));
        state.KitsNote.Should().BeNull();

        state.BatchCount = 1.2m;
        (state.Kits.Count, state.KitsNote).Should().Be((0, "Sweet Dough + Ube Flavour: weigh whole batches, or a half batch on top, not 1.2."));
        state.PrintCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task The_search_narrows_the_batches_and_the_pick_is_kept_across_a_load() => UiThread.RunAsync(async () =>
    {
        var state = await ShopStateAsync();
        state.Pick(state.Rows[1]);

        state.Search = "bun";
        state.Rows.Select(b => b.Name).Should().Equal("Sweet Dough + Ube Flavour");
        state.Search = "filling";
        (state.Rows.Single().Name, state.Selected!.Name).Should().Be(("Ube Filling", "Ube Filling"));
        state.Search = "";
        state.Pick(state.Rows[1]);

        await state.LoadCommand.ExecuteAsync();
        state.Selected!.Name.Should().Be("Sweet Dough + Ube Flavour");
    });

    [Test]
    public Task Print_Kit_Sheet_asks_for_the_kits_for_the_batches_typed() => UiThread.RunAsync(async () =>
    {
        var state = await ShopStateAsync();
        KitSheet? printed = null;
        using var _ = state.PrintRequests.Subscribe(sheet => printed = sheet);
        state.Pick(state.Rows[1]);
        state.BatchCount = 2m;

        await state.PrintCommand.ExecuteAsync();

        printed.Should().NotBeNull();
        (printed!.Title, printed.Caption, printed.PrintedAt).Should().Be(
            ("Sweet Dough + Ube Flavour", "Dough · 2 batches · 2,100 g · Made for Ube Bun, Ube Roll", Now));
        printed.Tables.Select(t => t.Heading).Should().Equal("Main Kit · 1,200 g", "Wet Kit · 900 g");
        printed.Tables[1].Lines.Should().Equal(new KitSheetLine("Water", 800m), new KitSheetLine("Ube Flavour", 100m));
    });

    [Test]
    public Task With_no_groups_the_kits_say_so() => UiThread.RunAsync(async () =>
    {
        _rms.Ingredients.Add(new(Flour, "Flour", 1, "Flour", "Purchased"));
        _rms.Mixes[SweetDough] = new RmsMixDetail(new RmsMix(SweetDough, "Sweet Dough", 1, "Dough", 1, 600m, null), [new RmsMixLine(Flour, "Flour", 600m, true)]);
        _rms.AddProduct(1, "Plain Roll", SweetDough, 25m);
        await SyncAsync(_rms);
        var state = await LoadedStateAsync();

        (state.Kits.Count, state.KitsNote).Should().Be((0, "There are no groups to weigh into. Add one on the Groups screen first."));
    });

    /// <summary>
    /// Main and Wet; the Sweet Dough (flour, and water in Wet) for a plain roll, and with ube flavour (in Wet too) for an
    /// ube roll and bun; an Ube Filling for a tart; and an R&amp;D roll, which makes no batch.
    /// </summary>
    private async Task<BatchesState> ShopStateAsync()
    {
        await AddGroupAsync("Main", 0);
        _wet = await AddGroupAsync("Wet", 1);
        _rms.Ingredients.AddRange(
        [
            new(Flour, "Flour", 1, "Flour", "Purchased"),
            new(Water, "Water", 2, "Liquids", "Purchased"),
            new(UbeFlavour, "Ube Flavour", 3, "Flavours", "Purchased"),
        ]);
        _rms.Mixes[SweetDough] = new RmsMixDetail(
            new RmsMix(SweetDough, "Sweet Dough", 1, "Dough", 1, 1000m, null),
            [new RmsMixLine(Flour, "Flour", 600m, true), new RmsMixLine(Water, "Water", 400m, false)]);
        _rms.Mixes[UbeFilling] = new RmsMixDetail(
            new RmsMix(UbeFilling, "Ube Filling", 2, "Filling", 2, 500m, null),
            [new RmsMixLine(UbeFlavour, "Ube Flavour", 500m, false)]);
        _rms.AddProduct(1, "Plain Roll", SweetDough, 25m);
        _rms.AddProduct(2, "Ube Roll", SweetDough, 25m, addIns: [new RmsPlanLine(UbeFlavour, "Ube Flavour", 50m)]);
        _rms.AddProduct(3, "Ube Bun", SweetDough, 30m, addIns: [new RmsPlanLine(UbeFlavour, "Ube Flavour", 50m)]);
        _rms.AddProduct(4, "Ube Tart", UbeFilling, 40m);
        _rms.AddProduct(5, "Test Roll", SweetDough, 25m, addIns: [new RmsPlanLine(Water, "Water", 10m)]);
        _rms.Products[^1] = _rms.Products[^1] with { Stage = "ResearchAndDevelopment" };
        await SyncAsync(_rms);
        var parts = new MixLinePartRepository(CreateDbContextFactory());
        await parts.SaveMixAsync(
            SweetDough,
            "Sweet Dough",
            [new LineDivision(Water, "Water", [new LinePart(_wet.Id, null)]), new LineDivision(UbeFlavour, "Ube Flavour", [new LinePart(_wet.Id, null)])],
            null,
            Cancellation);
        return await LoadedStateAsync();
    }

    private async Task<BatchesState> LoadedStateAsync()
    {
        var factory = CreateDbContextFactory();
        var state = new BatchesState(new RecipeCopyRepository(factory), new MixLinePartRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
