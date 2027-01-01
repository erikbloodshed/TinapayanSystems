using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Tests.Common.Fixtures;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Presentation.Prepare;

namespace TinapayanBMS.Presentation.Tests.Prepare;

/// <summary>
/// The Prepare screen against a real database, RMS stood in for and synced from: a worksheet from each of its three
/// sources and from the Plan screen, and Record Packs saving its packs and asking for their printout. The WPF app's PrepareViewModelTests, ported.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PrepareStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private readonly List<PrepSession> _printouts = [];

    private const int FlourCategory = 1, LiquidsCategory = 2, SugarsCategory = 3, SeasoningsCategory = 4;
    private const int Flour = 101, Water = 102, Sugar = 103, Salt = 104;
    private const int SugarSyrup = 900, SyrupBase = 77;
    private const int PandesalDough = 10, UbeFilling = 20, PandesalOwnDough = 30, Pandesal = 500;

    private static readonly DateTime Now = new(2026, 11, 2, 5, 30, 0);

    private readonly FakeRmsRecipeSource _rms = new();

    private ComponentGroup _main = null!, _dry = null!, _wet = null!;

    /// <summary>
    /// Main, Dry and Wet (12 hours). Pandesal Dough is flour, water and sugar, divided flour in Main, sugar in Dry and water
    /// in Wet; Ube Filling is sugar and salt, not divided. The product Pandesal has a dough of its own, 2,000 g of flour,
    /// water and a sugar syrup, divided as Pandesal Dough is, at 12 g a piece; the syrup is made from Syrup Base's 400 g a
    /// batch of sugar and water, its sugar in Dry but for 50 g a batch in Wet, and its water in Wet.
    /// </summary>
    private async Task AddBusinessAsync()
    {
        _main = await AddGroupAsync("Main", 0);
        _dry = await AddGroupAsync("Dry", 1);
        _wet = await AddGroupAsync("Wet", 2, useByHours: 12);

        _rms.Ingredients.AddRange(
        [
            new(Flour, "Flour", FlourCategory, "Flour", "Purchased", Allergens: ["Wheat"], TolerancePercent: 2m),
            new(Water, "Water", LiquidsCategory, "Liquids", "Purchased"),
            new(Sugar, "Sugar", SugarsCategory, "Sugars", "Purchased"),
            new(Salt, "Salt", SeasoningsCategory, "Seasonings", "Purchased"),
            new(SugarSyrup, "Sugar Syrup", SugarsCategory, "Sugars", "Made", 0m, null, null, SyrupBase),
        ]);
        _rms.Boms.AddRange([new(SugarSyrup, Sugar, 250m, false), new(SugarSyrup, Water, 150m, false)]);
        _rms.Mixes[PandesalDough] = new RmsMixDetail(
            new RmsMix(PandesalDough, "Pandesal Dough", 1, "Dough", 1, 1720m, null),
            [new(Flour, "Flour", 1000m, true), new(Water, "Water", 600m, false), new(Sugar, "Sugar", 120m, false)]);
        _rms.Mixes[UbeFilling] = new RmsMixDetail(
            new RmsMix(UbeFilling, "Ube Filling", 2, "Filling", 2, 305m, null),
            [new(Sugar, "Sugar", 300m, false), new(Salt, "Salt", 5m, false)]);
        _rms.Mixes[SyrupBase] = new RmsMixDetail(
            new RmsMix(SyrupBase, "Syrup Base", 3, "Syrup", 3, 400m, null),
            [new(Sugar, "Sugar", 250m, false), new(Water, "Water", 150m, false)]);
        _rms.Products.Add(new RmsProduct(Pandesal, "Pandesal", "Bread", "Production", false, 1));
        _rms.Recipes.Add(new RmsProductRecipe(
            Pandesal,
            1,
            [],
            [new RmsSection(PandesalOwnDough, "Dough", null, "Dough", "WeightPerPiece", 12m, [new(Flour, "Flour", 1000m), new(Water, "Water", 600m), new(SugarSyrup, "Sugar Syrup", 400m)], [])],
            RecipeVersion: 3,
            RecipeVersionSavedAt: Now));

        var parts = Parts();
        foreach (var dough in (int[])[PandesalDough, PandesalOwnDough])
        {
            await parts.SetAsync(dough, Water, [new(_wet.Id, null)], "Dough: Water", Cancellation);
            await parts.SetAsync(dough, dough == PandesalDough ? Sugar : SugarSyrup, [new(_dry.Id, null)], "Dough: Sugar", Cancellation);
        }

        await parts.SetAsync(SyrupBase, Sugar, [new(_dry.Id, null), new(_wet.Id, 50m)], "Syrup Base: Sugar", Cancellation);
        await parts.SetAsync(SyrupBase, Water, [new(_wet.Id, null)], "Syrup Base: Water", Cancellation);
        await SyncAsync(_rms);
    }

    private MixLinePartRepository Parts() => new(CreateDbContextFactory());

    private PrepareState CreateViewModel(bool confirm = true)
    {
        var factory = CreateDbContextFactory();
        var viewModel = new PrepareState(
            new RecipeCopyRepository(factory),
            new SavedPlanRepository(factory),
            new MixLinePartRepository(factory),
            new PackRepository(factory),
            new TestClock(Now),
            new LoggerConfiguration().CreateLogger());
        viewModel.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(confirm));
        viewModel.PrintRequests.Subscribe(_printouts.Add);
        return viewModel;
    }

    private static async Task AddAsync(PrepareState viewModel, int mixId, int batches, bool half = false)
    {
        viewModel.MixToAdd = viewModel.Mixes.Single(m => m.Id == mixId);
        viewModel.BatchesToAdd = batches;
        viewModel.AddHalfBatch = half;
        await viewModel.AddMixCommand.ExecuteAsync();
    }

    [Test]
    public Task An_approved_schedules_batch_sheets_are_weighed_a_batch_each_and_their_packs_carry_them() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var schedule = await ApprovedScheduleWithSheetsAsync();
        var viewModel = CreateViewModel();
        var printed = new List<IReadOnlyList<BatchSheetPrint>>();
        using var printing = viewModel.SheetRequests.Subscribe(printed.Add);
        await viewModel.LoadCommand.ExecuteAsync();

        var option = viewModel.Schedules.Should().ContainSingle().Subject;
        option.Label.Should().Be($"{schedule} · Sat 7 Nov · 3 Batch Sheets");
        viewModel.ScheduleToUse = option;
        await viewModel.UseScheduleCommand.ExecuteAsync();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Sections.Select(s => s.Title).Should().Equal(
            "Pandesal Dough · batch 1 of 2 · BS-2026-0001", "Pandesal Dough · batch 2 of 2 · BS-2026-0002", "Sugar Syrup · made ingredient · BS-2026-0003");
        viewModel.IssuesNote.Should().BeNull();

        await viewModel.PrintSheetsCommand.ExecuteAsync();
        var sheets = printed.Should().ContainSingle().Subject;
        sheets.Select(s => (s.Number, s.BatchText, s.OrdersServed)).Should().Equal(
            ("BS-2026-0001", "batch 1 of 2", "SO-1"), ("BS-2026-0002", "batch 2 of 2", "SO-1"), ("BS-2026-0003", "made ingredient", "SO-1"));
        sheets[0].Kits.Select(k => k.Group).Should().Equal("Main", "Dry", "Wet");
        sheets[0].Kits[0].Lines.Should().ContainSingle(l => l.Ingredient == "Flour").Which.Tolerance.Should().Be(2m);

        await viewModel.RecordCommand.ExecuteAsync();

        viewModel.ErrorMessage.Should().BeNull();
        var packs = await SavedPacksAsync();
        packs.Where(p => p.RoleName != PackRules.MadeIngredientRole).Should().HaveCount(6, "two batches, each in Main, Dry and Wet");
        packs.Should().OnlyContain(p => p.BatchSheetId != null);
        packs.SelectMany(p => p.Lines).Where(l => l.RmsIngredientId == Flour).Should().OnlyContain(l => l.TolerancePercent == 2m, "each line keeps its tolerance as it was weighed");
        packs.Where(p => p.MixName == "Sugar Syrup").Should().OnlyContain(p => p.RecipeFingerprint != null, "each is stamped with the recipe of the mix it is made from, as it was weighed");
        packs.Where(p => p.MixName == "Pandesal Dough").Should().OnlyContain(p => p.RecipeFingerprint == null, "the copy has no mix 30 for the product's recipe to name");
        packs.Where(p => p.RoleName == PackRules.MadeIngredientRole).Select(p => p.MixName).Distinct().Should().Equal("Sugar Syrup");
        packs[0].PrepSession!.Source.Should().Be(Domain.Enums.PrepSource.Schedule);

        viewModel.ScheduleToUse = viewModel.Schedules.Single();
        viewModel.ScheduleToUse.Label.Should().EndWith("3 Batch Sheets, 3 weighed");
        await viewModel.UseScheduleCommand.ExecuteAsync();
        viewModel.SuccessMessage.Should().Be($"Every Batch Sheet of {schedule} has been weighed.");
    });

    /// <summary>An accepted order for 300 Pandesal on Saturday, its schedule saved, approved and its Batch Sheets issued.</summary>
    private async Task<string> ApprovedScheduleWithSheetsAsync()
    {
        var store = await AddStoreAsync();
        await AddBusinessStaffAsync();
        var factory = CreateDbContextFactory();
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(new ProductionOrder
            {
                Kind = Domain.Enums.OrderKind.Replenishment, StoreId = store.Id, OrderNumber = "SO-1", ReceivedAt = Now, NeededOn = new DateOnly(2026, 11, 7),
                Status = Domain.Enums.OrderStatus.Accepted, AcceptedAt = Now,
                Lines = [new ProductionOrderLine { SortOrder = 1, ProductId = Pandesal, ProductName = "Pandesal", Quantity = 300m }],
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var plans = new SavedPlanRepository(factory);
        var orderId = (await new ProductionOrderRepository(factory).GetSummariesAsync(Cancellation)).Single().Id;
        var plan = await plans.SaveAsync(
            new SavedPlan
            {
                Name = "Saturday", SavedAt = Now, MakeOn = new DateOnly(2026, 11, 7), PreparedBy = "Ana Reyes",
                Lines = [new() { ProductId = Pandesal, ProductName = "Pandesal", Units = 300m }],
                Orders = [new SavedPlanOrder { ProductionOrderId = orderId }],
            },
            Cancellation);
        var approved = await plans.ApproveAsync(plan.Id, plan.Version, "Ben Cruz", Now, Cancellation);
        var sheet = ApplicationCore.Planning.PlanSheetBuilder.Build([(Pandesal, 300m)], await new RecipeCopyRepository(factory).GetPlanningDataAsync(Cancellation), false);
        var drafts = ApplicationCore.Rules.BatchSheetRules.Drafts(
            sheet.Mixes.Select(m => new ApplicationCore.Rules.MixToIssue(m.SubAssemblyId, m.Name, m.Batches, m.For, m.ProductIds ?? [])),
            sheet.Prepared.Select(p => new ApplicationCore.Rules.PreparedToIssue(p.IngredientId, p.SubAssemblyId, p.Name, p.Grams)),
            [new ApplicationCore.Rules.OrderServed("SO-1", [Pandesal])]);
        await plans.IssueSheetsAsync(approved.Id, approved.Version, drafts, Now, Cancellation);
        return approved.ScheduleNumber!;
    }

    private async Task<List<Pack>> SavedPacksAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Packs.Include(p => p.Lines).Include(p => p.PrepSession).OrderBy(p => p.Id).ToListAsync(Cancellation);
    }

    [Test]
    public Task The_mixes_and_products_are_read_from_the_copy_and_the_saved_plans_with_them() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan
            {
                Name = "Saturday",
                SavedAt = Now,
                MakeOn = new DateOnly(2026, 11, 7),
                HalfBatches = true,
                Lines = [new() { ProductId = Pandesal, ProductName = "Pandesal", Units = 300m }],
            },
            Cancellation);
        _rms.Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS.");
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.ExecuteAsync();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Mixes.Select(m => m.Name).Should().Equal("Pandesal Dough", "Ube Filling", "Syrup Base");
        viewModel.Products.Select(p => p.Name).Should().Equal("Pandesal");
        viewModel.Plans.Single().Should().Match<PlanOption>(p => p.Label.StartsWith("Saturday · ", StringComparison.Ordinal) && p.Details.StartsWith("1 product, half batches allowed", StringComparison.Ordinal));
    });

    [Test]
    public Task A_mix_picked_goes_on_the_worksheet_in_its_groups_its_packs_counted() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();

        await AddAsync(viewModel, PandesalDough, 2, half: true);

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Pandesal Dough is on the worksheet: 2½ batches.");
        viewModel.Summary.Should().Be("1 mix · 9 packs");
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal Dough × 2½ batches");
        viewModel.Lines.Select(l => (l.Mix, l.Group, l.Ingredient, l.PerBatch, l.Total)).Should().Equal(
            ("Pandesal Dough · 2½ batches", "Main · 1,000 g a batch", "Flour", 1000m, 2500m),
            ("Pandesal Dough · 2½ batches", "Dry · 120 g a batch", "Sugar", 120m, 300m),
            ("Pandesal Dough · 2½ batches", "Wet · 600 g a batch", "Water", 600m, 1500m));
        viewModel.BlockedNote.Should().BeNull();
    });

    [Test]
    public Task Adding_a_mix_already_on_the_worksheet_gives_it_the_new_batches() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();

        await AddAsync(viewModel, PandesalDough, 2);
        await AddAsync(viewModel, PandesalDough, 1);

        viewModel.Summary.Should().Be("1 mix · 3 packs");
    });

    [Test]
    public Task Record_Packs_saves_a_numbered_pack_per_group_per_batch_and_asks_for_their_printout() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        await AddAsync(viewModel, PandesalDough, 1, half: true);

        await viewModel.RecordCommand.ExecuteAsync();

        viewModel.ErrorMessage.Should().BeNull();
        var packs = await SavedPacksAsync();
        packs.Select(p => (p.BatchNumber, p.BatchFraction, p.GroupName, p.TotalGrams)).Should().Equal(
            (1, 1m, "Main", 1000m), (1, 1m, "Dry", 120m), (1, 1m, "Wet", 600m), (2, 0.5m, "Main", 500m), (2, 0.5m, "Dry", 60m), (2, 0.5m, "Wet", 300m));
        packs.Should().AllSatisfy(p =>
        {
            p.PreparedAt.Should().Be(Now);
            p.Status.Should().Be(PackStatus.OnHand);
            p.PrepSession!.Source.Should().Be(PrepSource.Mixes);
            p.PrepSession.SourceDescription.Should().Be("Pandesal Dough × 1½ batches");
        });
        packs.Single(p => p is { BatchNumber: 1, GroupName: "Wet" }).UseBy.Should().Be(Now.AddHours(12));
        packs.Single(p => p is { BatchNumber: 1, GroupName: "Main" }).UseBy.Should().BeNull();

        viewModel.SuccessMessage.Should().Be($"Recorded 6 packs, numbered #{packs[0].Id} to #{packs[^1].Id}.");
        _printouts.Should().ContainSingle().Which.Packs.Should().HaveCount(6);
        viewModel.LastRecorded.Should().BeSameAs(_printouts[0]);
        await viewModel.PrintCommand.ExecuteAsync();
        _printouts.Should().HaveCount(2, "Print opens the printout of the packs recorded last again");
        viewModel.Lines.Should().BeEmpty("the worksheet is emptied once it is recorded");
    });

    [Test]
    public Task Record_Packs_does_nothing_unless_confirmed() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var viewModel = CreateViewModel(confirm: false);
        await viewModel.LoadCommand.ExecuteAsync();
        await AddAsync(viewModel, PandesalDough, 1);

        await viewModel.RecordCommand.ExecuteAsync();

        (await SavedPacksAsync()).Should().BeEmpty();
        viewModel.Lines.Should().NotBeEmpty();
        _printouts.Should().BeEmpty();
    });

    [Test]
    public Task A_mix_nobody_divided_is_one_pack_a_batch_in_the_first_group() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        await AddAsync(viewModel, UbeFilling, 2);

        viewModel.Summary.Should().Be("1 mix · 2 packs");
        viewModel.Lines.Select(l => (l.Group, l.Ingredient)).Should().Equal(("Main · 305 g a batch", "Sugar"), ("Main · 305 g a batch", "Salt"));
        viewModel.BlockedNote.Should().BeNull();
    });

    [Test]
    public Task An_ingredient_split_between_groups_is_recorded_in_each_of_their_packs() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await Parts().SetAsync(UbeFilling, Sugar, [new(_main.Id, null), new(_wet.Id, 100m)], "Ube Filling: Sugar", Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        await AddAsync(viewModel, UbeFilling, 0, half: true);

        viewModel.Lines.Select(l => (l.Group, l.Ingredient, l.PerBatch, l.Total)).Should().Equal(
            ("Main · 205 g a batch", "Sugar", 200m, 100m), ("Main · 205 g a batch", "Salt", 5m, 2.5m), ("Wet · 100 g a batch", "Sugar", 100m, 50m));
        await viewModel.RecordCommand.ExecuteAsync();

        viewModel.ErrorMessage.Should().BeNull();
        var packs = await SavedPacksAsync();
        packs.Select(p => (p.GroupName, p.TotalGrams)).Should().Equal(("Main", 102.5m), ("Wet", 50m));
        packs[0].Lines.Select(l => (l.IngredientName, l.Grams)).Should().Equal(("Sugar", 100m), ("Salt", 2.5m));
        packs[1].Lines.Select(l => (l.IngredientName, l.Grams)).Should().Equal(("Sugar", 50m));
    });

    [Test]
    public Task A_worksheet_with_a_line_split_into_more_than_the_recipe_has_names_it_and_isnt_recorded() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await Parts().SetAsync(UbeFilling, Sugar, [new(_main.Id, null), new(_dry.Id, 400m)], "Ube Filling: Sugar", Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        await AddAsync(viewModel, UbeFilling, 1);

        viewModel.BlockedNote.Should().Be(
            "Some ingredients are split into more than the recipe has: Ube Filling (Sugar: 400 g of 300 g). Move grams back on the Mixes screen, then record again.");

        await viewModel.RecordCommand.ExecuteAsync();

        viewModel.ErrorMessage.Should().Be(viewModel.BlockedNote);
        (await SavedPacksAsync()).Should().BeEmpty();
    });

    [Test]
    public Task A_product_is_planned_here_its_mixes_and_made_ingredients_making_the_worksheet_with_RMS_off() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        _rms.Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS.");
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        viewModel.SelectedSource = viewModel.Sources.Single(s => s.Source == PrepSource.Product);
        viewModel.ProductToPlan = viewModel.Products.Single();
        viewModel.UnitsToPlan = 300;
        viewModel.HalfBatches = true;

        await viewModel.PlanProductCommand.ExecuteAsync();

        // 300 pieces of 12 g from a 2,000 g dough are 1.8 batches, so 2 even in half batches; they take 800 g of syrup.
        viewModel.ErrorMessage.Should().BeNull();
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal × 300");
        viewModel.Summary.Should().Be("2 mixes · 8 packs");
        viewModel.Lines.Select(l => l.Mix).Distinct().Should().Equal("Pandesal Dough · 2 batches", "Sugar Syrup · 1 batch");
        viewModel.IssuesNote.Should().BeNull();

        await viewModel.RecordCommand.ExecuteAsync();
        var packs = await SavedPacksAsync();
        // The syrup's 800 g are 2 of Syrup Base's 400 g batches, so 100 g of its sugar goes in Wet.
        packs.Where(p => p.MixName == "Sugar Syrup").Select(p => (p.RoleName, p.GroupName, p.TotalGrams, p.RmsSubAssemblyId)).Should().Equal(
            (PackRules.MadeIngredientRole, "Dry", 400m, SyrupBase), (PackRules.MadeIngredientRole, "Wet", 400m, SyrupBase));
        packs.Single(p => p is { MixName: "Sugar Syrup", GroupName: "Wet" }).Lines.Select(l => (l.IngredientName, l.Grams)).Should().Equal(
            ("Sugar", 100m), ("Water", 300m));
        packs.Where(p => p.MixName == "Pandesal Dough" && p.BatchNumber == 1).Select(p => (p.GroupName, p.TotalGrams, p.RmsSubAssemblyId)).Should().Equal(
            ("Main", 1000m, PandesalOwnDough), ("Dry", 400m, PandesalOwnDough), ("Wet", 600m, PandesalOwnDough));
        packs[0].PrepSession!.Source.Should().Be(PrepSource.Product);
    });

    [Test]
    public Task A_saved_plan_is_planned_as_it_was_saved_and_its_packs_are_for_its_day() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var saturday = new DateOnly(2026, 11, 7);
        await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan { Name = "Saturday", SavedAt = Now, MakeOn = saturday, Lines = [new() { ProductId = Pandesal, ProductName = "Pandesal", Units = 600m }] },
            Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        viewModel.SelectedSource = viewModel.Sources.Single(s => s.Source == PrepSource.Plan);
        viewModel.PlanToUse = viewModel.Plans.Single();

        await viewModel.UsePlanCommand.ExecuteAsync();
        await viewModel.RecordCommand.ExecuteAsync();

        // 600 pieces of 12 g from 2,000 g are 3.6 batches: 4 of the dough, each in 3 packs, and the syrup in 2.
        var packs = await SavedPacksAsync();
        packs.Should().HaveCount(14);
        packs[0].PrepSession.Should().Match<PrepSession>(s => s.Source == PrepSource.Plan && s.ForDate == saturday && s.SourceDescription.StartsWith("Saturday · ", StringComparison.Ordinal));
    });

    [Test]
    public Task A_plan_from_the_Plan_screen_becomes_the_worksheet() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var data = await new RecipeCopyRepository(CreateDbContextFactory()).GetPlanningDataAsync(Cancellation);
        var sheet = PlanSheetBuilder.Build([(Pandesal, 300m)], data);
        var viewModel = CreateViewModel();

        await viewModel.TakePlanAsync(sheet, "Pandesal × 300", new DateOnly(2026, 11, 7));

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal × 300");
        viewModel.Lines.Select(l => l.Mix).Distinct().Should().Equal("Pandesal Dough · 2 batches", "Sugar Syrup · 1 batch");
        viewModel.BlockedNote.Should().BeNull();
        viewModel.Lines.Where(l => l.Mix == "Sugar Syrup · 1 batch").Select(l => (l.Group, l.Ingredient, l.PerBatch)).Should().Contain(
            ("Wet · 400 g a batch", "Sugar", 100m), "the syrup's 800 g are 2 of Syrup Base's batches, which were read for it, though the screen had not loaded");
    });

    [Test]
    public Task Remove_Mix_takes_the_selected_lines_mix_off_the_worksheet() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.ExecuteAsync();
        await AddAsync(viewModel, PandesalDough, 1);
        await AddAsync(viewModel, UbeFilling, 1);

        viewModel.SelectedLine = viewModel.Lines.First(l => l.Ingredient == "Salt");
        await viewModel.RemoveMixCommand.ExecuteAsync();

        viewModel.SuccessMessage.Should().Be("Ube Filling removed.");
        viewModel.Lines.Select(l => l.Mix).Distinct().Should().Equal("Pandesal Dough · 1 batch");
        viewModel.BlockedNote.Should().BeNull();
        viewModel.WorksheetTitle.Should().Be("Worksheet: Pandesal Dough × 1 batch");
    });
}
