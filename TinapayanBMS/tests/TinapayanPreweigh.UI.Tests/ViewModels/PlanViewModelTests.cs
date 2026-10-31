using System.Reactive.Linq;
using AwesomeAssertions;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Tests.Common.Fixtures;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.Tests.ViewModels;

/// <summary>
/// The Plan screen against a real database, its recipes synced from RMS stood in for: the plan's products, the mixing
/// sheet worked out as they change, the spare, saved plans, and Weigh this plan.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class PlanViewModelTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 1, Water = 2, Cheese = 3;
    private const int SweetDough = 10;
    private const int CheeseRoll = 100, PlainRoll = 101;

    private static readonly DateTime Now = new(2026, 11, 6, 17, 0, 0);

    private readonly FakeRmsRecipeSource _rms = new();
    private readonly List<PlanToWeigh> _weighed = [];
    private readonly InMemorySettingsStore _settings = new();

    /// <summary>A 1,000 g Sweet Dough at 25 g a piece, 40 a batch: plain rolls of it, and cheese rolls with 100 g of cheese in each batch.</summary>
    private async Task AddShopAsync()
    {
        _rms.Ingredients.AddRange([new(Flour, "Flour", 1, "Flour", "Purchased"), new(Water, "Water", 2, "Liquids", "Purchased"), new(Cheese, "Cheese", 3, "Dairy", "Purchased")]);
        _rms.Mixes[SweetDough] = new(new(SweetDough, "Sweet Dough", 1, "Dough", 1, 1000m, null), [new(Flour, "Flour", 600m, true), new(Water, "Water", 400m, false)]);
        _rms.Materials.AddRange([new(Flour, "Flour", "Ingredient", "g", 0.05m, "sack", 25000m, 1250m), new(Water, "Water", "Ingredient", "g", 0m, null, 1m, null)]);
        _rms.AddProduct(PlainRoll, "Plain Roll", SweetDough, 25m, category: "Bread", costing: new(12m, 10m, 12m, 5m), wastagePercent: 3m);
        _rms.AddProduct(CheeseRoll, "Cheese Roll", SweetDough, 27.5m, addIns: [new(Cheese, "Cheese", 100m)]);
        await SyncAsync(_rms);
    }

    private PlanViewModel CreateViewModel(bool confirm = true)
    {
        ReactiveUIBootstrapper.EnsureInitialized();
        var factory = CreateDbContextFactory();
        var viewModel = new PlanViewModel(new RecipeCopyRepository(factory), new SavedPlanRepository(factory), _settings, new TestClock(Now), new LoggerConfiguration().CreateLogger());
        viewModel.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(confirm));
        viewModel.WeighRequested.RegisterHandler(interaction =>
        {
            _weighed.Add(interaction.Input);
            interaction.SetOutput(RxVoid.Default);
        });
        return viewModel;
    }

    private static async Task AddAsync(PlanViewModel viewModel, int productId, long units)
    {
        viewModel.ProductToAdd = viewModel.Products.Single(p => p.Id == productId);
        viewModel.UnitsToAdd = units;
        await viewModel.AddLineCommand.Execute();
    }

    [Fact]
    public async Task OpenByName_opens_the_saved_plan_a_name_means_best_as_the_Vim_command_line_asks()
    {
        await AddShopAsync();
        var plans = new SavedPlanRepository(CreateDbContextFactory());
        await plans.SaveAsync(new SavedPlan { Name = "Weekday", SavedAt = Now, Lines = [new() { ProductId = CheeseRoll, ProductName = "Cheese Roll", Units = 40m }] }, Cancellation);
        await plans.SaveAsync(new SavedPlan { Name = "Saturday", SavedAt = Now, Lines = [new() { ProductId = PlainRoll, ProductName = "Plain Roll", Units = 80m }] }, Cancellation);
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        viewModel.OpenByName("sat").Should().BeTrue();

        await WaitUntilAsync(() => viewModel.Title == "Saturday");
        viewModel.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Plain Roll", 80m));
        viewModel.OpenByName("sunday").Should().BeFalse();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        condition().Should().BeTrue("the screen should have settled");
    }

    [Fact]
    public async Task The_sheet_is_worked_out_as_products_are_added_and_their_units_typed_over()
    {
        await AddShopAsync();
        _rms.Unavailable = new RmsUnavailableException("Couldn't reach TinapayanRMS.");
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await AddAsync(viewModel, PlainRoll, 30);

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.Sheet.Should().ContainSingle().Which.Should().Match<SheetRow>(r =>
            r.Name == "Sweet Dough" && r.For == "Plain Roll 30 pcs" && r.Batches == 1m && r.Grams == 1000m && r.Spare == "10 pcs");
        viewModel.Sheet[0].Ingredients.Should().Equal(new SheetIngredientRow("Flour", 600m, 600m), new SheetIngredientRow("Water", 400m, 400m));
        viewModel.Summary.Should().Be("1 mix to make");
        viewModel.HasChanges.Should().BeTrue();

        viewModel.Lines.Single().Units = 50;

        viewModel.Sheet.Single().Batches.Should().Be(2m, "50 pieces of a 40-piece batch take 2");
    }

    [Fact]
    public async Task A_product_with_add_ins_of_its_own_is_a_mix_of_its_own_and_half_batches_round_to_halves()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 50);
        await AddAsync(viewModel, CheeseRoll, 20);

        viewModel.HalfBatches = true;

        viewModel.Sheet.Select(r => (r.Name, r.Batches)).Should().Equal(("Sweet Dough", 1.5m), ("Sweet Dough + Cheese", 0.5m));
    }

    [Fact]
    public async Task Use_the_spare_adds_the_units_the_batches_have_room_for()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);

        var spare = viewModel.SpareUses.Should().ContainSingle().Subject;
        spare.Text.Should().Be("10 Plain Roll");
        await viewModel.UseSpareCommand.Execute(spare);

        viewModel.Lines.Single().Units.Should().Be(40m);
        viewModel.Sheet.Single().Batches.Should().Be(1m);
        viewModel.SpareUses.Should().BeEmpty();
    }

    [Fact]
    public async Task A_plan_is_saved_opened_again_and_saved_over()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);
        viewModel.MakeOn = new DateTime(2026, 11, 7);
        viewModel.PlanName = "Saturday";

        await viewModel.SavePlanCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        viewModel.SuccessMessage.Should().Be("Saturday was saved.");
        viewModel.HasChanges.Should().BeFalse();
        viewModel.Title.Should().Be("Saturday");
        viewModel.Plans.Should().ContainSingle().Which.Label.Should().StartWith("Saturday · ");

        await viewModel.ClearCommand.Execute();
        viewModel.Lines.Should().BeEmpty();
        viewModel.Title.Should().Be("New plan");

        viewModel.SelectedPlan = viewModel.Plans.Single();
        await viewModel.OpenPlanCommand.Execute();
        viewModel.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Plain Roll", 30m));
        viewModel.MakeOn.Should().Be(new DateTime(2026, 11, 7));
        viewModel.Sheet.Should().ContainSingle();

        viewModel.Lines.Single().Units = 80;
        viewModel.Title.Should().Be("Saturday (changed)");
        await viewModel.SavePlanCommand.Execute();

        var saved = (await new SavedPlanRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        saved.Lines.Single().Units.Should().Be(80m);
        saved.MakeOn.Should().Be(new DateOnly(2026, 11, 7));
    }

    [Fact]
    public async Task Opening_over_changes_not_saved_asks_first()
    {
        await AddShopAsync();
        await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan { Name = "Weekday", SavedAt = Now, Lines = [new() { ProductId = CheeseRoll, ProductName = "Cheese Roll", Units = 40m }] }, Cancellation);
        var viewModel = CreateViewModel(confirm: false);
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);

        viewModel.SelectedPlan = viewModel.Plans.Single();
        await viewModel.OpenPlanCommand.Execute();

        viewModel.Lines.Select(l => l.ProductName).Should().Equal("Plain Roll");
    }

    [Fact]
    public async Task Delete_takes_the_open_plan_away_and_leaves_its_products_in_the_table()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);
        viewModel.PlanName = "Saturday";
        await viewModel.SavePlanCommand.Execute();

        await viewModel.DeletePlanCommand.Execute();

        viewModel.SuccessMessage.Should().Be("Saturday was deleted.");
        viewModel.Plans.Should().BeEmpty();
        viewModel.OpenPlan.Should().BeNull();
        viewModel.Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task A_plan_without_a_name_isnt_saved()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);

        await viewModel.SavePlanCommand.Execute();

        viewModel.ErrorMessage.Should().Be(SavedPlanRules.NameRequiredText);
        viewModel.Plans.Should().BeEmpty();
    }

    [Fact]
    public async Task Weigh_this_plan_hands_the_sheet_over_named_for_its_products_or_its_saved_name()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        (await viewModel.WeighCommand.CanExecute.FirstAsync()).Should().BeFalse("there's nothing to weigh yet");
        await AddAsync(viewModel, PlainRoll, 30);

        await viewModel.WeighCommand.Execute();
        viewModel.PlanName = "Saturday";
        viewModel.MakeOn = new DateTime(2026, 11, 7);
        await viewModel.SavePlanCommand.Execute();
        await viewModel.WeighCommand.Execute();

        _weighed.Should().HaveCount(2);
        _weighed[0].Description.Should().Be("Plain Roll × 30");
        _weighed[1].Description.Should().StartWith("Saturday · ");
        _weighed[1].MakeOn.Should().Be(new DateOnly(2026, 11, 7));
        _weighed[1].Sheet.Mixes.Single().Name.Should().Be("Sweet Dough");
    }

    [Fact]
    public async Task The_plan_says_what_it_sells_for_and_what_to_buy()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();

        await AddAsync(viewModel, PlainRoll, 30);

        // 30 at 12.00 sell for 360.00, 321.43 before VAT; at a base cost of 5.00 that's 171.43 profit.
        viewModel.Lines.Single().Sales.Should().Be(360m);
        viewModel.Lines.Single().PiecesText.Should().Be("30 pcs");
        viewModel.MoneyText.Should().StartWith("Sales 360.00 · Profit 171.43");
        viewModel.SalesNote.Should().BeNull("it has a Current Price");
        viewModel.Requisition.Select(r => (r.Name, r.Needed, r.Buy)).Should().Equal(("Flour", 600m, 1m), ("Water", 400m, (decimal?)null));
        viewModel.RequisitionText.Should().Be("Cost 30.00 · Buy cost 1,250.00");
    }

    [Fact]
    public async Task What_was_made_is_saved_with_the_plan_and_adds_up_in_Production_Results()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);

        viewModel.Lines.Single().MadeUnits = 28;
        viewModel.Lines.Single().LeftoverUnits = 2;
        viewModel.PlanName = "Saturday";
        await viewModel.SavePlanCommand.Execute();

        viewModel.ErrorMessage.Should().BeNull();
        var result = viewModel.Results.Should().ContainSingle().Subject;
        result.Should().Match<ApplicationCore.Planning.ProductionResultRow>(r => r.Category == "Bread" && r.PlannedPieces == 30m && r.MadePieces == 28m && r.LeftoverPieces == 2m);
        result.Note.Should().Be("Short by more than its Wastage %", "2 of 30 short is 6.7%, over its 3%");
    }

    [Fact]
    public async Task The_table_is_kept_so_the_next_start_opens_on_it()
    {
        await AddShopAsync();
        var first = CreateViewModel();
        await first.LoadCommand.Execute();
        await AddAsync(first, PlainRoll, 30);
        first.HalfBatches = true;

        var next = CreateViewModel();
        await next.LoadCommand.Execute();

        next.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Plain Roll", 30m));
        next.HalfBatches.Should().BeTrue();
        next.HasChanges.Should().BeTrue();
        next.Sheet.Single().Batches.Should().Be(1m);
    }

    [Fact]
    public async Task A_cleared_or_opened_table_is_kept_as_it_is_now()
    {
        await AddShopAsync();
        await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan { Name = "Weekday", SavedAt = Now, Lines = [new() { ProductId = CheeseRoll, ProductName = "Cheese Roll", Units = 40m }] }, Cancellation);
        var first = CreateViewModel();
        await first.LoadCommand.Execute();
        await AddAsync(first, PlainRoll, 30);

        await first.ClearCommand.Execute();
        var afterClear = CreateViewModel();
        await afterClear.LoadCommand.Execute();
        afterClear.Lines.Should().BeEmpty();

        afterClear.SelectedPlan = afterClear.Plans.Single();
        await afterClear.OpenPlanCommand.Execute();
        var afterOpen = CreateViewModel();
        await afterOpen.LoadCommand.Execute();
        afterOpen.Title.Should().Be("Weekday");
        afterOpen.HasChanges.Should().BeFalse();
        afterOpen.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Cheese Roll", 40m));
    }

    [Fact]
    public async Task With_nothing_kept_the_plan_for_today_opens_by_itself()
    {
        await AddShopAsync();
        await new SavedPlanRepository(CreateDbContextFactory()).SaveAsync(
            new SavedPlan { Name = "Friday", SavedAt = Now, MakeOn = DateOnly.FromDateTime(Now), Lines = [new() { ProductId = PlainRoll, ProductName = "Plain Roll", Units = 80m }] },
            Cancellation);
        var viewModel = CreateViewModel();

        await viewModel.LoadCommand.Execute();

        viewModel.Title.Should().Be("Friday");
        viewModel.Lines.Single().Units.Should().Be(80m);
        viewModel.SuccessMessage.Should().Be("Friday, the plan for today, is open.");
    }

    [Fact]
    public async Task Print_hands_over_the_plan_as_the_tables_show_it()
    {
        await AddShopAsync();
        var viewModel = CreateViewModel();
        await viewModel.LoadCommand.Execute();
        await AddAsync(viewModel, PlainRoll, 30);
        TinapayanPreweigh.UI.Printing.PlanPrintout? printed = null;
        viewModel.ShowPrintout.RegisterHandler(interaction =>
        {
            printed = interaction.Input;
            interaction.SetOutput(RxVoid.Default);
        });

        await viewModel.PrintCommand.Execute();

        printed!.Orders.Single().Should().Be(new TinapayanPreweigh.UI.Printing.PlanPrintLine("Plain Roll", 30m, "30 pcs", 360m, viewModel.Lines.Single().Profit));
        printed.Mixes.Single().Name.Should().Be("Sweet Dough");
        printed.Sheet.Requisition.Should().HaveCount(2);
    }
}
