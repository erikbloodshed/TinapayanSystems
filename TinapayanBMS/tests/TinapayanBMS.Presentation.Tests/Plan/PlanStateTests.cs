using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Plan;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Plan;

/// <summary>
/// The Plan view against a real database, its recipes synced from RMS stood in for: a plan's products, the mixing sheet
/// worked out as they change, the spare, saved plans, Production Results, Weigh this Plan and Print, as the WPF app's Plan
/// screen had them (its PlanViewModelTests, ported); and the record view's own: a tab for each plan and for each new one,
/// undo, a Save refused over another PC's, and the WPF app's table opening in a tab.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PlanStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Flour = 1, Water = 2, Cheese = 3;
    private const int SweetDough = 10;
    private const int CheeseRoll = 100, PlainRoll = 101;
    private static readonly DateTime Now = new(2026, 11, 6, 17, 0, 0);

    private readonly FakeRmsRecipeSource _rms = new();
    private readonly List<PlanToWeigh> _weighed = [];
    private readonly List<PlanPrintout> _printed = [];
    private readonly StubKeptTable _kept = new();
    private HeldSheets? _plans;

    [Test]
    public Task OpenByName_opens_the_saved_plan_a_name_means_best_as_the_Vim_command_line_asks() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await SavePlanAsync("Weekday", CheeseRoll, 40m);
        await SavePlanAsync("Saturday", PlainRoll, 80m);
        var view = await LoadedViewAsync();

        view.OpenByName("sat").Should().BeTrue();
        view.Form!.HeaderTitle.Should().Be("Saturday");
        view.Form.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Plain Roll", 80m));
        view.OpenByName("sunday").Should().BeFalse();
    });

    [Test]
    public Task The_view_opens_on_a_new_plan_whose_sheet_is_worked_out_as_products_are_added_and_typed_over() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        _rms.Unavailable = new RmsUnavailableException("Could not reach TinapayanRMS.");
        var view = await LoadedViewAsync();
        var form = view.Form!;

        form.HeaderTitle.Should().Be(PlanForm.NewTitle);
        await AddAsync(form, PlainRoll, 30);

        form.ErrorMessage.Should().BeNull();
        form.Sheet.Should().ContainSingle().Which.Should().Match<SheetRow>(r =>
            r.Name == "Sweet Dough" && r.For == "Plain Roll 30 pcs" && r.Batches == 1m && r.Grams == 1000m && r.Spare == "10 pcs");
        form.Sheet[0].Ingredients.Should().Equal(new SheetIngredientRow("Flour", 600m, 600m), new SheetIngredientRow("Water", 400m, 400m));
        form.Summary.Should().Be("1 mix to make");
        form.HasUnsavedChanges.Should().BeTrue();
        form.Lines.Single().Units = 50;
        form.Sheet.Single().Batches.Should().Be(2m, "50 pieces of a 40-piece batch take 2");
    });

    [Test]
    public Task A_product_with_add_ins_of_its_own_is_a_mix_of_its_own_and_half_batches_round_to_halves() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var form = (await LoadedViewAsync()).Form!;

        await AddAsync(form, PlainRoll, 50);
        await AddAsync(form, CheeseRoll, 20);
        form.HalfBatches = true;

        form.Sheet.Select(r => (r.Name, r.Batches)).Should().Equal(("Sweet Dough", 1.5m), ("Sweet Dough + Cheese", 0.5m));
    });

    [Test]
    public Task Use_the_spare_adds_the_units_the_batches_have_room_for() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var form = (await LoadedViewAsync()).Form!;
        await AddAsync(form, PlainRoll, 30);

        var spare = form.SpareUses.Should().ContainSingle().Subject;
        spare.Text.Should().Be("10 Plain Roll");
        await form.UseSpareCommand.ExecuteAsync(spare);

        form.Lines.Single().Units.Should().Be(40m);
        form.Sheet.Single().Batches.Should().Be(1m);
        form.SpareUses.Should().BeEmpty();
    });

    [Test]
    public Task A_plan_is_saved_opened_again_and_saved_over() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;
        await AddAsync(form, PlainRoll, 30);
        form.MakeOn = new DateOnly(2026, 11, 7);
        form.PlanName = "Saturday";

        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("Saturday was saved.");
        (form.HasUnsavedChanges, form.HeaderTitle).Should().Be((false, "Saturday"));
        view.List.Rows.Should().ContainSingle().Which.Name.Should().Be("Saturday");
        view.List.Nodes.Single().DayText.Should().Be("Sat 7 Nov");

        await view.NewCommand.ExecuteAsync();
        view.Form!.Lines.Should().BeEmpty();
        view.OpenRecord(view.List.Rows.Single().Id);
        form = view.Form!;
        form.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Plain Roll", 30m));
        form.MakeOn.Should().Be(new DateOnly(2026, 11, 7));
        form.Lines.Single().Units = 80;
        form.HasUnsavedChanges.Should().BeTrue();
        await form.SaveCommand.ExecuteAsync();

        var saved = (await Plans().GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        saved.Lines.Single().Units.Should().Be(80m);
        saved.MakeOn.Should().Be(new DateOnly(2026, 11, 7));
    });

    [Test]
    public Task Save_as_New_saves_a_copy_and_leaves_the_plan_opened_as_it_was() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var saturday = await SavePlanAsync("Saturday", PlainRoll, 30m);
        var view = await LoadedViewAsync();
        view.OpenRecord(saturday.Id);
        var form = view.Form!;
        form.PlanName = "Sunday";
        form.Lines.Single().Units = 60;

        await form.SaveAsNewCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (await Plans().GetAllAsync(Cancellation)).Select(p => (p.Name, p.Lines.Single().Units)).Should().BeEquivalentTo([("Saturday", 30m), ("Sunday", 60m)]);
        form.HeaderTitle.Should().Be("Sunday", "the tab shows the copy now");
    });

    [Test]
    public Task Delete_takes_the_saved_plan_away_and_closes_its_tab() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var saturday = await SavePlanAsync("Saturday", PlainRoll, 30m);
        var view = await LoadedViewAsync();
        view.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        view.OpenRecord(saturday.Id);

        await view.Form!.DeleteCommand.ExecuteAsync();

        view.List.Rows.Should().BeEmpty();
        view.Tabs.Holding(saturday.Id).Should().BeNull();
        (await Plans().GetAllAsync(Cancellation)).Should().BeEmpty();
    });

    [Test]
    public Task A_plan_without_a_name_isnt_saved() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await LoadedViewAsync();
        await AddAsync(view.Form!, PlainRoll, 30);

        await view.Form!.SaveCommand.ExecuteAsync();

        view.Form.ErrorMessage.Should().Be(SavedPlanRules.NameRequiredText);
        view.List.Rows.Should().BeEmpty();
    });

    [Test]
    public Task Weigh_this_Plan_hands_the_sheet_over_named_for_its_products_or_its_saved_name() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var form = (await LoadedViewAsync()).Form!;
        form.WeighCommand.CanExecute().Should().BeFalse("there is nothing to weigh yet");
        await AddAsync(form, PlainRoll, 30);

        await form.WeighCommand.ExecuteAsync();
        form.PlanName = "Saturday";
        form.MakeOn = new DateOnly(2026, 11, 7);
        await form.SaveCommand.ExecuteAsync();
        await form.WeighCommand.ExecuteAsync();

        _weighed.Should().HaveCount(2);
        _weighed[0].Description.Should().Be("Plain Roll × 30");
        _weighed[1].Description.Should().Be("Saturday · Sat 7 Nov");
        _weighed[1].MakeOn.Should().Be(new DateOnly(2026, 11, 7));
        _weighed[1].Sheet.Mixes.Single().Name.Should().Be("Sweet Dough");
    });

    [Test]
    public Task The_plan_says_what_it_sells_for_and_what_to_buy() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var form = (await LoadedViewAsync()).Form!;

        await AddAsync(form, PlainRoll, 30);

        // 30 at 12.00 sell for 360.00, 321.43 before VAT; at a base cost of 5.00 that's 171.43 profit.
        form.Lines.Single().Sales.Should().Be(360m);
        form.Lines.Single().PiecesText.Should().Be("30 pcs");
        form.MoneyText.Should().StartWith("Sales 360.00 · Profit 171.43");
        form.SalesNote.Should().BeNull("it has a Current Price");
        form.Requisition.Select(r => (r.Name, r.Needed, r.Buy)).Should().Equal(("Flour", 600m, 1m), ("Water", 400m, (decimal?)null));
        form.RequisitionText.Should().Be("Cost 30.00 · Purchase cost 1,250.00");
    });

    [Test]
    public Task What_was_made_is_saved_with_the_plan_and_adds_up_in_Production_Results() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;
        await AddAsync(form, PlainRoll, 30);

        form.Lines.Single().MadeUnits = 28;
        form.Lines.Single().LeftoverUnits = 2;
        form.PlanName = "Saturday";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        var result = view.Results.Should().ContainSingle().Subject;
        result.Should().Match<ProductionResultRow>(r => r.Category == "Bread" && r.PlannedPieces == 30m && r.MadePieces == 28m && r.LeftoverPieces == 2m);
        result.Note.Should().Be("Short by more than its Wastage %", "2 of 30 short is 6.7%, over its 3%");
    });

    [Test]
    public Task The_WPF_apps_table_opens_in_a_tab_of_its_own_once_with_its_changes_unsaved() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var saturday = await SavePlanAsync("Saturday", PlainRoll, 30m);
        _kept.Table = new PlanDraft([new(PlainRoll, "Plain Roll", 50m, null, null)], HalfBatches: true, new DateOnly(2026, 11, 7), saturday.Id, "Saturday", HasChanges: true);

        var view = await LoadedViewAsync();

        var form = view.Form!;
        (form.HeaderTitle, form.HalfBatches, form.HasUnsavedChanges).Should().Be(("Saturday", true, true));
        form.Lines.Single().Units.Should().Be(50m);
        form.Sheet.Single().Batches.Should().Be(1.5m);
        _kept.Table.Should().BeNull("it is taken once");
        await view.LoadCommand.ExecuteAsync();
        view.Tabs.All.Should().ContainSingle();
    });

    [Test]
    public Task With_nothing_kept_the_plan_for_today_opens_by_itself() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await SavePlanAsync("Friday", PlainRoll, 80m, makeOn: DateOnly.FromDateTime(Now));

        var view = await LoadedViewAsync();

        view.Form!.HeaderTitle.Should().Be("Friday");
        view.Form.Lines.Single().Units.Should().Be(80m);
        view.Form.SuccessMessage.Should().Be("Friday, the plan for today, is open.");
    });

    [Test]
    public Task Print_hands_over_the_plan_as_the_tables_show_it() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var form = (await LoadedViewAsync()).Form!;
        await AddAsync(form, PlainRoll, 30);

        await form.PrintCommand.ExecuteAsync();

        var printed = _printed.Should().ContainSingle().Subject;
        printed.Orders.Single().Should().Be(new PlanPrintLine("Plain Roll", 30m, "30 pcs", 360m, form.Lines.Single().Profit));
        printed.Mixes.Single().Name.Should().Be("Sweet Dough");
        printed.Sheet.Requisition.Should().HaveCount(2);
        printed.Title.Should().Be("Production Plan");
    });

    [Test]
    public Task The_Vim_keys_print_prints_the_plan_in_the_tab_showing() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await LoadedViewAsync();
        view.PrintCommand.CanExecute().Should().BeFalse("an empty plan has nothing to print");
        await AddAsync(view.Form!, PlainRoll, 30);

        await view.PrintCommand.ExecuteAsync();

        _printed.Should().ContainSingle().Which.Orders.Single().Product.Should().Be("Plain Roll");
    });

    [Test]
    public Task Undo_takes_an_added_product_back_and_Redo_puts_it_back() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var form = (await LoadedViewAsync()).Form!;
        await AddAsync(form, PlainRoll, 30);

        await form.UndoCommand.ExecuteAsync();
        (form.Lines.Count, form.HasUnsavedChanges, form.Sheet.Count).Should().Be((0, false, 0));

        await form.RedoCommand.ExecuteAsync();
        form.Lines.Single().Units.Should().Be(30m);
        form.Sheet.Should().ContainSingle();
    });

    [Test]
    public Task A_Save_over_another_pcs_save_is_refused_and_what_is_typed_stays() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var saturday = await SavePlanAsync("Saturday", PlainRoll, 30m);
        var view = await LoadedViewAsync();
        view.OpenRecord(saturday.Id);
        var form = view.Form!;
        form.Lines.Single().Units = 40;

        var stored = (await Plans().GetAllAsync(Cancellation)).Single();
        stored.Name = "Saturday Big";
        await Plans().SaveAsync(stored, Cancellation);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Saturday Big"));
        (form.Lines.Single().Units, form.HasUnsavedChanges).Should().Be((40m, true));
    });

    [Test]
    public Task New_opens_a_tab_of_its_own_beside_a_plan_with_changes() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await LoadedViewAsync();
        await AddAsync(view.Form!, PlainRoll, 30);

        await view.NewCommand.ExecuteAsync();

        view.Tabs.All.Should().HaveCount(2, "the plan with changes keeps its tab");
        view.Form!.Lines.Should().BeEmpty();
    });

    [Test]
    public Task Take_the_orders_combines_the_days_accepted_orders_and_saving_numbers_the_schedule() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await AcceptedOrdersAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;

        form.OrdersDay.Should().Be(Saturday, "it offers tomorrow's orders to start with");
        await form.TakeOrdersCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("2 orders were taken into the plan.");
        (form.MakeOn, form.HalfBatches, form.IsSchedule, form.PlanName).Should().Be((Saturday, false, true, "Sat 7 Nov 2026"));
        form.Lines.Select(l => (l.ProductName, l.Units)).Should().Equal(("Plain Roll", 80m), ("Cheese Roll", 20m));
        form.Orders.Select(o => o.OrderNumber).Should().Equal("SO-1", "SO-2");

        form.Lines[0].Shift = "AM";
        form.PreparedBy = "Ana Reyes";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.ScheduleNumber, form.HasUnsavedChanges).Should().Be(("PS-2026-0001", false));
        form.ScheduleText.Should().StartWith("PS-2026-0001 · Draft");
        form.Lines[0].Shift.Should().Be("AM");
    });

    [Test]
    public Task A_schedule_is_approved_by_someone_else_then_fixed_until_revised() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await AcceptedOrdersAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;
        await form.TakeOrdersCommand.ExecuteAsync();
        form.PreparedBy = "Ana Reyes";
        await form.SaveCommand.ExecuteAsync();
        form.Approvers.Should().Equal(["Ben Cruz"], "whoever prepared it is not offered, nor anyone but a Production Supervisor");
        form.ApproverToPick = "ana reyes";

        await form.ApproveCommand.ExecuteAsync();
        form.ErrorMessage.Should().StartWith("ana reyes prepared the schedule, so another person approves it");

        form.ApproverToPick = "Ben Cruz";
        await form.ApproveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("PS-2026-0001 was approved.");
        (form.IsApproved, form.ApprovedBy).Should().Be((true, "Ben Cruz"));
        (form.AddLineCommand.CanExecute(), form.TakeOrdersCommand.CanExecute(), form.ApproveCommand.CanExecute()).Should().Be((false, false, false));

        await form.ReviseCommand.ExecuteAsync();

        (form.IsApproved, form.Revision, form.TakeOrdersCommand.CanExecute()).Should().Be((false, 1, true));
    });

    [Test]
    public Task An_approved_schedule_issues_its_batch_sheets_once_a_revision() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await AcceptedOrdersAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;
        await form.TakeOrdersCommand.ExecuteAsync();
        form.PreparedBy = "Ana Reyes";
        await form.SaveCommand.ExecuteAsync();
        form.IssueSheetsCommand.CanExecute().Should().BeFalse("it is not approved");
        form.ApproverToPick = "Ben Cruz";
        await form.ApproveCommand.ExecuteAsync();

        await form.IssueSheetsCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.SuccessMessage.Should().Be("Batch Sheets BS-2026-0001 to BS-2026-0003 were issued. Weigh and print in Prepare.");
        form.SheetsText.Should().StartWith("Batch Sheets BS-2026-0001 to BS-2026-0003: 3 issued.");
        form.Sheets.OrderBy(s => s.Number).Select(s => (s.MixName, s.Allergens)).Should().Equal(
            ("Sweet Dough", ""), ("Sweet Dough", ""), ("Sweet Dough + Cheese", "Milk"));
        form.IssueSheetsCommand.CanExecute().Should().BeFalse("its revision's sheets are issued");

        await form.ReviseCommand.ExecuteAsync();
        await Settle.UntilAsync(form, () => form.Sheets.All(s => s.VoidedAt is not null) && form.Sheets.Count == 3, () => form.SheetsText);
        form.SheetsText.Should().Be("Batch Sheets are issued once the schedule is approved.");
    });

    [Test]
    public Task An_answer_that_comes_after_a_newer_one_leaves_the_sheets_as_they_are() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await AcceptedOrdersAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;
        await form.TakeOrdersCommand.ExecuteAsync();
        form.PreparedBy = "Ana Reyes";
        await form.SaveCommand.ExecuteAsync();
        form.ApproverToPick = "Ben Cruz";

        // What the approval reads, that there are no sheets yet, comes once they've been issued.
        var approval = _plans!.HoldAnswers();
        await form.ApproveCommand.ExecuteAsync();
        _plans.AnswerAtOnce();
        await form.IssueSheetsCommand.ExecuteAsync();
        approval.SetResult();
        await Settle.UntilAsync(form, () => form.Sheets.Count == 3, () => form.SheetsText);

        // And what the revision reads comes once a new plan has taken the form's place.
        var revision = _plans.HoldAnswers();
        await form.ReviseCommand.ExecuteAsync();
        await view.NewCommand.ExecuteAsync();
        revision.SetResult();
        await Settle.UntilAsync(form, () => form.Sheets.Count == 0, () => form.SheetsText);
    });

    [Test]
    public Task The_schedule_prints_each_products_orders_and_ready_time() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        await AcceptedOrdersAsync();
        var view = await LoadedViewAsync();
        var printed = new List<SchedulePrintout>();
        using var printing = view.ScheduleRequests.Subscribe(printed.Add);
        var form = view.Form!;
        await form.TakeOrdersCommand.ExecuteAsync();

        await form.PrintScheduleCommand.ExecuteAsync();

        var schedule = printed.Should().ContainSingle().Subject;
        schedule.Lines.Select(l => (l.Product, l.Units, l.Orders, l.ReadyBy)).Should().Equal(
            ("Plain Roll", 80m, "SO-1, SO-2", "6:00 AM"), ("Cheese Roll", 20m, "SO-2", "8:00 AM"));
        schedule.Mixes.Should().NotBeEmpty();
        (schedule.ApprovedAt, schedule.RecipesAsOf).Should().Be((null, new DateTime(2026, 10, 31, 7, 0, 0)));
    });

    [Test]
    public Task Take_the_orders_says_so_when_the_day_has_none() => UiThread.RunAsync(async () =>
    {
        await AddBusinessAsync();
        var view = await LoadedViewAsync();
        var form = view.Form!;

        await form.TakeOrdersCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("There are no accepted orders for Sat 7 Nov that are not on another plan.");
        form.Lines.Should().BeEmpty();
    });

    private static readonly DateOnly Saturday = new(2026, 11, 7);

    /// <summary>Two accepted orders for Saturday: 30 plain rolls at 6:00, and 50 plain and 20 cheese rolls at 8:00.</summary>
    private async Task AcceptedOrdersAsync()
    {
        var store = await AddStoreAsync();
        await using var dbContext = CreateDbContext();
        dbContext.ProductionOrders.AddRange(
            AcceptedOrder(store.Id, "SO-1", new TimeOnly(6, 0), (PlainRoll, "Plain Roll", 30m)),
            AcceptedOrder(store.Id, "SO-2", new TimeOnly(8, 0), (PlainRoll, "Plain Roll", 50m), (CheeseRoll, "Cheese Roll", 20m)));
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private static ProductionOrder AcceptedOrder(int storeId, string number, TimeOnly at, params (int Id, string Name, decimal Quantity)[] lines) => new()
    {
        Kind = Domain.Enums.OrderKind.Replenishment,
        StoreId = storeId,
        OrderNumber = number,
        ReceivedAt = Now.AddDays(-2),
        NeededOn = Saturday,
        NeededAt = at,
        Status = Domain.Enums.OrderStatus.Accepted,
        AcceptedAt = Now.AddDays(-1),
        Lines = [.. lines.Select((l, i) => new ProductionOrderLine { SortOrder = i + 1, ProductId = l.Id, ProductName = l.Name, Quantity = l.Quantity })],
    };

    /// <summary>A 1,000 g Sweet Dough at 25 g a piece, 40 a batch: plain rolls of it, and cheese rolls with 100 g of cheese in each batch.</summary>
    private async Task AddBusinessAsync()
    {
        await AddBusinessStaffAsync();
        _rms.Ingredients.AddRange([new(Flour, "Flour", 1, "Flour", "Purchased"), new(Water, "Water", 2, "Liquids", "Purchased"), new(Cheese, "Cheese", 3, "Dairy", "Purchased", Allergens: ["Milk"])]);
        _rms.Mixes[SweetDough] = new(new(SweetDough, "Sweet Dough", 1, "Dough", 1, 1000m, null), [new(Flour, "Flour", 600m, true), new(Water, "Water", 400m, false)]);
        _rms.Materials.AddRange([new(Flour, "Flour", "Ingredient", "g", 0.05m, "sack", 25000m, 1250m), new(Water, "Water", "Ingredient", "g", 0m, null, 1m, null)]);
        _rms.AddProduct(PlainRoll, "Plain Roll", SweetDough, 25m, category: "Bread", costing: new(12m, 10m, 12m, 5m), wastagePercent: 3m);
        _rms.AddProduct(CheeseRoll, "Cheese Roll", SweetDough, 27.5m, addIns: [new(Cheese, "Cheese", 100m)]);
        await SyncAsync(_rms);
    }

    private SavedPlanRepository Plans() => new(CreateDbContextFactory());

    private Task<SavedPlan> SavePlanAsync(string name, int productId, decimal units, DateOnly? makeOn = null) =>
        Plans().SaveAsync(
            new SavedPlan
            {
                Name = name,
                SavedAt = Now,
                MakeOn = makeOn,
                Lines = [new() { ProductId = productId, ProductName = productId == PlainRoll ? "Plain Roll" : "Cheese Roll", Units = units }],
            },
            Cancellation);

    private async Task<PlanState> LoadedViewAsync()
    {
        var factory = CreateDbContextFactory();
        _plans = new HeldSheets(new SavedPlanRepository(factory));
        var view = new PlanState(
            new RecipeCopyRepository(factory), _plans, _kept, new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        view.WeighRequests.Subscribe(_weighed.Add);
        view.PrintRequests.Subscribe(_printed.Add);
        await view.LoadCommand.ExecuteAsync();
        return view;
    }

    private static async Task AddAsync(PlanForm form, int productId, int units)
    {
        form.ProductToAdd = form.View.Products.Single(p => p.Id == productId);
        form.UnitsToAdd = units;
        await form.AddLineCommand.ExecuteAsync();
    }

    /// <summary>The WPF app's table on this PC, or none.</summary>
    private sealed class StubKeptTable : IKeptPlanTable
    {
        public PlanDraft? Table { get; set; }

        public PlanDraft? Take()
        {
            var table = Table;
            Table = null;
            return table;
        }
    }
}
