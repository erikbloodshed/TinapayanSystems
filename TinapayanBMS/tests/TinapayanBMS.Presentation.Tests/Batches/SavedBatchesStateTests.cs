using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Batches;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Batches;

/// <summary>
/// The Batches screen's Saved tab against a real database, RMS stood in for: a batch saved by name with its mix,
/// multiplier and products, laid out in the mix's kits and each product's share; a product another saved batch holds not
/// to be ticked; one that no longer uses the mix refused at Save; and a save over another PC's refused.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SavedBatchesStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 101, Water = 102, UbeFlavour = 103;
    private const int SweetDough = 10, UbeFilling = 20;
    private const int PlainRoll = 1, UbeRoll = 2, UbeBun = 3, UbeTart = 4;
    private static readonly DateTime Now = new(2026, 12, 7, 6, 0, 0);

    private readonly FakeRmsRecipeSource _rms = new();

    [Test]
    public Task A_new_batch_is_saved_with_its_mix_multiplier_and_products_and_laid_out_in_kits_and_shares() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessAsync();
        var form = await SavedAsync(view, "Rolls", 2m, PlainRoll, UbeRoll);

        (form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges, form.CanPickRecipe).Should().Be(("Rolls was saved.", "Rolls", false, false));
        view.List.Nodes.Should().ContainSingle().Which.MixText.Should().Be("Sweet Dough × 2");
        view.List.Rows.Single().Members.Select(m => m.ProductName).Should().Equal("Plain Roll", "Ube Roll");
        form.Kits.Select(k => (k.Title, string.Join(", ", k.Lines.Select(l => $"{l.Ingredient} {l.Grams:0.#}")))).Should().Equal(
            ("Main · 1,200 g", "Flour 1200"), ("Wet · 800 g", "Water 800"));
        form.Caption.Should().Be("Dough · 2,000 g for 1 batch · Plain Roll takes it as it is");
        form.Shares.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ShareSection("Ube Roll: per 1,000 g of Sweet Dough taken", [new KitLine(new WeighLine(UbeFlavour, "Ube Flavour", 50m), "Wet")]));
        form.LayoutNote.Should().BeNull();

        form.BatchCount = 1.5m;
        form.Kits.Select(k => k.Title).Should().Equal("Main · 1,800 g", "Wet · 1,200 g");
        form.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task The_mix_picked_names_the_batch_and_is_one_undo_step() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessAsync();
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;

        form.PickRecipe(view.Recipes.Single(r => r.SubAssemblyId == SweetDough));
        form.Tick(form.MemberChoices.Single(c => c.ProductId == UbeBun), true);
        form.Name.Should().Be("Sweet Dough");
        form.MemberChoices.Select(c => (c.Product, c.IsTicked)).Should().Equal(("Plain Roll", false), ("Ube Bun", true), ("Ube Roll", false));

        form.PickRecipe(view.Recipes.Single(r => r.SubAssemblyId == UbeFilling));
        (form.Name, form.MemberChoices.Single().Product, form.MemberChoices.Single().IsTicked).Should().Be(("Ube Filling", "Ube Tart", false));

        await form.UndoCommand.ExecuteAsync();
        (form.Name, form.RecipeId).Should().Be(("Sweet Dough", SweetDough));
        form.MemberChoices.Single(c => c.ProductId == UbeBun).IsTicked.Should().BeTrue();
    });

    [Test]
    public Task A_product_another_saved_batch_of_the_mix_holds_is_shown_but_not_ticked() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessAsync();
        await SavedAsync(view, "Rolls", 1m, UbeRoll);
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;

        form.PickRecipe(view.Recipes.Single(r => r.SubAssemblyId == SweetDough));
        var held = form.MemberChoices.Single(c => c.ProductId == UbeRoll);
        (held.HeldBy, held.CanTick, held.Note).Should().Be(("Rolls", false, "in Rolls"));
        form.Tick(held, true);

        form.MemberChoices.Single(c => c.ProductId == UbeRoll).IsTicked.Should().BeFalse();
    });

    [Test]
    public Task A_product_that_no_longer_uses_the_mix_is_said_and_refused_at_Save_until_unticked() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessAsync();
        await new SavedBatchRepository(CreateDbContextFactory()).SaveAsync(
            new SavedBatch
            {
                Name = "Rolls",
                RmsSubAssemblyId = SweetDough,
                MixName = "Sweet Dough",
                Multiplier = 1m,
                Members = [new SavedBatchMember { RmsProductId = PlainRoll, ProductName = "Plain Roll" }, new SavedBatchMember { RmsProductId = UbeTart, ProductName = "Ube Tart" }],
            },
            Cancellation);
        await view.LoadCommand.ExecuteAsync();
        view.OpenRecord(view.List.Rows.Single().Id);
        var form = view.Form!;

        var stale = form.MemberChoices.Single(c => c.ProductId == UbeTart);
        (stale.IsStale, stale.IsTicked, stale.Note).Should().Be((true, true, "no longer uses it"));
        form.LayoutNote.Should().Be("Ube Tart no longer uses Sweet Dough.");
        form.Multiplier = 3m;
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be("Ube Tart no longer uses Sweet Dough. Clear it, then save.");

        form.Tick(stale, false);
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        view.List.Rows.Single().Members.Select(m => m.ProductName).Should().Equal("Plain Roll");
    });

    [Test]
    public Task Print_Kit_Sheet_asks_for_the_kits_then_each_products_share_with_its_kits() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessAsync();
        var form = await SavedAsync(view, "Rolls", 2m, PlainRoll, UbeRoll);
        KitSheet? printed = null;
        using var _ = view.PrintRequests.Subscribe(sheet => printed = sheet);

        await view.PrintCommand.ExecuteAsync();

        printed.Should().NotBeNull();
        (printed!.Title, printed.Caption, printed.PrintedAt).Should().Be(
            ("Rolls", "Sweet Dough × 2 · Dough · 2,000 g for 1 batch · Plain Roll takes it as it is", Now));
        printed.Tables.Select(t => (t.Heading, t.ShowsKit)).Should().Equal(
            ("Main Kit · 1,200 g", false), ("Wet Kit · 800 g", false), ("Ube Roll: per 1,000 g of Sweet Dough taken", true));
        printed.Tables[2].Lines.Should().Equal(new KitSheetLine("Ube Flavour", 50m, "Wet"));
        form.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task A_save_over_another_pcs_is_refused() => UiThread.RunAsync(async () =>
    {
        var view = await BusinessAsync();
        var form = await SavedAsync(view, "Rolls", 1m, PlainRoll);
        var repository = new SavedBatchRepository(CreateDbContextFactory());
        var other = (await repository.GetAllAsync(Cancellation)).Single();
        other.Multiplier = 4m;
        await repository.SaveAsync(other, Cancellation);

        ((IUndoRecorder)form).AsUndoStep(() => form.Multiplier = 2m);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Rolls"));
    });

    /// <summary>
    /// Main and Wet; the Sweet Dough (flour, and water in Wet) for a plain roll, and with ube flavour (in Wet too) for an
    /// ube roll and bun; and an Ube Filling for a tart.
    /// </summary>
    private async Task<SavedBatchesState> BusinessAsync()
    {
        await AddGroupAsync("Main", 0);
        var wet = await AddGroupAsync("Wet", 1);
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
        _rms.AddProduct(PlainRoll, "Plain Roll", SweetDough, 25m);
        _rms.AddProduct(UbeRoll, "Ube Roll", SweetDough, 25m, addIns: [new RmsPlanLine(UbeFlavour, "Ube Flavour", 50m)]);
        _rms.AddProduct(UbeBun, "Ube Bun", SweetDough, 30m, addIns: [new RmsPlanLine(UbeFlavour, "Ube Flavour", 50m)]);
        _rms.AddProduct(UbeTart, "Ube Tart", UbeFilling, 40m);
        await SyncAsync(_rms);
        await new MixLinePartRepository(CreateDbContextFactory()).SaveMixAsync(
            SweetDough,
            "Sweet Dough",
            [new LineDivision(Water, "Water", [new LinePart(wet.Id, null)]), new LineDivision(UbeFlavour, "Ube Flavour", [new LinePart(wet.Id, null)])],
            null,
            Cancellation);
        var factory = CreateDbContextFactory();
        var view = new SavedBatchesState(
            new SavedBatchRepository(factory), new RecipeCopyRepository(factory), new MixLinePartRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        return view;
    }

    private static async Task<SavedBatchForm> SavedAsync(SavedBatchesState view, string name, decimal multiplier, params int[] products)
    {
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;
        form.PickRecipe(view.Recipes.Single(r => r.SubAssemblyId == SweetDough));
        form.Name = name;
        form.Multiplier = multiplier;
        foreach (var product in products)
        {
            form.Tick(form.MemberChoices.Single(c => c.ProductId == product), true);
        }

        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        return form;
    }
}
