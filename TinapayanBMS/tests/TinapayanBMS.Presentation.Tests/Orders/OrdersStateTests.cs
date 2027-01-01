using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Orders;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Orders;

/// <summary>
/// The Orders view, the Order Register of SOP-PRD-001: an order logged, checked as it's typed, accepted only when its
/// checks pass and QA has decided where it must, offered an alternative, closed as not accepted, changed after
/// acceptance, released, printed; and the record view's own: a Save refused over another PC's.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class OrdersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int Pandesal = 1;
    private const int CreamPuff = 2;

    // Monday 30 November 2026, 9:00 AM.
    private static readonly DateTime Now = new(2026, 11, 30, 9, 0, 0);
    private static readonly DateOnly Saturday = new(2026, 12, 5);

    [Test]
    public Task A_new_order_starts_received_now_from_the_main_store_and_is_saved() => UiThread.RunAsync(async () =>
    {
        var (view, main) = await BusinessAsync();
        var form = await NewOrderAsync(view);

        (form.Status, form.StoreId, form.ReceivedAt, form.Kind, form.TabTitle).Should().Be((OrderStatus.Received, main.Id, Now, OrderKind.SalesOrder, "New order"));
        await FillAsync(form, "SO-1", (Pandesal, 40m));
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges).Should().Be(("Order SO-1 was saved.", "SO-1", false));
        view.List.Rows.Should().ContainSingle().Which.Should().Match<ApplicationCore.Interfaces.OrderSummary>(o =>
            o.OrderNumber == "SO-1" && o.StoreName == "Main Store" && o.CustomerName == "Maria Santos" && o.Units == 40m);
        view.List.Tree.Roots.Should().ContainSingle().Which.Day.Should().Be(Saturday);
    });

    [Test]
    public Task The_checks_show_as_its_typed_and_a_failing_one_stops_acceptance() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        await RulesAsync(new ProductRule { RmsProductId = Pandesal, CachedName = "Pandesal", MinimumNoticeHours = 48 });
        var form = await NewOrderAsync(view);
        await FillAsync(form, "SO-1", (Pandesal, 40m));
        form.NeededOn = new DateOnly(2026, 12, 1);
        await SettledChecksAsync(form, () => form.Checks.Any(c => c.Outcome == CheckOutcome.Failed));

        form.Checks.Should().ContainSingle().Which.Text.Should().StartWith("Pandesal needs at least 48 hours of notice.");
        await form.AcceptCommand.ExecuteAsync();

        form.ErrorMessage.Should().StartWith("It cannot be accepted as ordered. Pandesal needs at least 48 hours of notice.");
        form.Status.Should().Be(OrderStatus.Received);

        form.NeededOn = Saturday;
        await SettledChecksAsync(form, () => form.Checks.All(c => c.Outcome == CheckOutcome.Passed));
        await form.AcceptCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.CanEdit).Should().Be((OrderStatus.Accepted, false));
        (form.StatusText, form.StatusTone).Should().Be(("Accepted", FormTone.Open));
        form.StatusDetail.Should().StartWith("Mon 30 Nov 2026");
        form.SuccessMessage.Should().Be("Order SO-1 accepted. Print the acceptance for the Main Store.");
    });

    [Test]
    public Task A_high_risk_order_over_qas_limit_waits_for_qas_decision() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        await RulesAsync(new ProductRule { RmsProductId = CreamPuff, CachedName = "Cream Puff", IsHighRisk = true, MaxPerDay = 100m, StorageInstructions = "Keep chilled." });
        var form = await NewOrderAsync(view);
        await FillAsync(form, "SO-2", (CreamPuff, 150m));
        await SettledChecksAsync(form, () => form.ShowsQa);

        await form.AcceptCommand.ExecuteAsync();
        form.ErrorMessage.Should().StartWith("QA must decide first.");

        form.QaDecision = QaDecision.AcceptWithConditions;
        form.QaDecidedBy = "Carla Diaz";
        form.QaConditions = "Chilled transport";
        await form.AcceptCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.Status.Should().Be(OrderStatus.Accepted);
        form.ShowsQa.Should().BeTrue("QA's decision stays on the accepted order");

        OrderPrintout? printed = null;
        using var printing = view.PrintRequests.Subscribe(p => printed = p);
        await form.PrintCommand.ExecuteAsync();
        printed.Should().NotBeNull();
        (printed!.IsAccepted, printed.QaConditions).Should().Be((true, "Chilled transport"));
        printed.Lines.Should().ContainSingle().Which.Should().Be(new OrderPrintLine("Cream Puff", 150m, "Keep chilled."));
    });

    [Test]
    public Task An_alternative_is_offered_then_agreed_to_and_accepted() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var form = await SavedOrderAsync(view, "SO-3", (Pandesal, 500m));
        using var asking = form.AskText.RegisterHandler(ask => ask.SetOutput("300 on Saturday, 200 on Sunday"));

        await form.OfferAlternativeCommand.ExecuteAsync();

        (form.Status, form.StatusText, form.StatusTone).Should().Be((OrderStatus.AwaitingAnswer, "Awaiting answer", FormTone.Partial));
        form.StatusDetail.Should().Be("Offered: 300 on Saturday, 200 on Sunday");
        form.AcceptCommand.CanExecute().Should().BeFalse("the customer has not answered");

        await form.CustomerAgreesCommand.ExecuteAsync();
        form.Status.Should().Be(OrderStatus.Received);
        ((IUndoRecorder)form).AsUndoStep(() => form.Lines[0].Quantity = 300m);
        await form.AcceptCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.Status.Should().Be(OrderStatus.Accepted);
        view.List.Rows.Single().Units.Should().Be(300m);
    });

    [Test]
    public Task Not_accepted_asks_the_reason_and_closes_it_and_cancelling_does_nothing() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var form = await SavedOrderAsync(view, "SO-4", (Pandesal, 40m));
        string? answer = null;
        using var asking = form.AskText.RegisterHandler(ask => ask.SetOutput(answer));

        await form.NotAcceptedCommand.ExecuteAsync();
        form.Status.Should().Be(OrderStatus.Received, "the question was cancelled");

        answer = "The customer wanted it sooner";
        await form.NotAcceptedCommand.ExecuteAsync();

        form.Status.Should().Be(OrderStatus.NotAccepted);
        (form.StatusText, form.StatusTone).Should().Be(("Not accepted", FormTone.Cancelled));
        form.StatusDetail.Should().EndWith(": The customer wanted it sooner");
        view.List.VisibleRows.Should().BeEmpty("Current shows no closed order");
        view.List.Show = OrderShow.Closed;
        view.List.VisibleRows.Should().ContainSingle();
    });

    [Test]
    public Task A_change_after_acceptance_is_a_new_order_that_replaces_it_once_accepted() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var original = await SavedOrderAsync(view, "SO-5", (Pandesal, 40m));
        await original.AcceptCommand.ExecuteAsync();
        var originalId = original.EditingId;

        await original.ChangeCommand.ExecuteAsync();
        var change = view.Form!; // in the preview tab the accepted order was in, which had nothing unsaved

        (change.EditingId, change.OrderNumber, change.ChangeOfOrderId, change.HasUnsavedChanges).Should().Be((0, "SO-5-C1", originalId, true));
        ((IUndoRecorder)change).AsUndoStep(() => change.Lines[0].Quantity = 60m);
        await change.SaveCommand.ExecuteAsync();
        await change.AcceptCommand.ExecuteAsync();

        change.ErrorMessage.Should().BeNull();
        view.List.Show = OrderShow.All;
        view.List.Rows.Select(o => (o.OrderNumber, o.Status, o.Units)).Should().BeEquivalentTo(
            [("SO-5", OrderStatus.Replaced, 40m), ("SO-5-C1", OrderStatus.Accepted, 60m)]);
    });

    [Test]
    public Task An_accepted_order_is_released() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var form = await SavedOrderAsync(view, "SO-6", (Pandesal, 40m));
        await form.AcceptCommand.ExecuteAsync();

        await form.ReleaseCommand.ExecuteAsync();

        (form.Status, form.SuccessMessage).Should().Be((OrderStatus.Released, "Order SO-6 was released."));
    });

    [Test]
    public Task A_save_over_another_pcs_is_refused_and_what_is_typed_stays() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var form = await SavedOrderAsync(view, "SO-7", (Pandesal, 40m));
        var repository = new ProductionOrderRepository(CreateDbContextFactory());
        var other = await repository.GetAsync(form.EditingId, Cancellation);
        other!.Notes = "From the other computer";
        await repository.SaveAsync(other, Cancellation);

        form.Notes = "Mine";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("order SO-7"));
        form.Notes.Should().Be("Mine");
    });

    [Test]
    public Task Only_an_order_being_checked_can_be_deleted() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var form = await SavedOrderAsync(view, "SO-8", (Pandesal, 40m));
        view.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));

        form.DeleteCommand.CanExecute().Should().BeTrue();
        await form.DeleteCommand.ExecuteAsync();

        view.List.Rows.Should().BeEmpty();
    });

    private async Task<(OrdersState View, Store Main)> BusinessAsync()
    {
        await AddBusinessStaffAsync();
        var main = await AddStoreAsync("Main Store");
        await AddStoreAsync("Branch 2");
        await AddRecipeProductAsync(Pandesal, "Pandesal");
        await AddRecipeProductAsync(CreamPuff, "Cream Puff");
        var factory = CreateDbContextFactory();
        var view = new OrdersState(
            new ProductionOrderRepository(factory), new StoreRepository(factory), new RecipeCopyRepository(factory), new StaffRepository(factory), new TestClock(Now),
            new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        return (view, main);
    }

    private Task RulesAsync(ProductRule rule) => new ProductRuleRepository(CreateDbContextFactory()).SaveAsync(rule, null, Cancellation);

    private static async Task<OrderForm> NewOrderAsync(OrdersState view)
    {
        await view.NewCommand.ExecuteAsync();
        return view.Form!;
    }

    /// <summary>Types in an order for Saturday as the form would be filled in, the product added through the add strip.</summary>
    private static async Task FillAsync(OrderForm form, string number, params (int ProductId, decimal Quantity)[] lines)
    {
        form.OrderNumber = number;
        form.CustomerName = "Maria Santos";
        form.NeededOn = Saturday;
        foreach (var (productId, quantity) in lines)
        {
            form.ProductToAdd = form.View.Products.Single(p => p.Id == productId);
            form.QuantityToAdd = quantity;
            await form.AddLineCommand.ExecuteAsync();
        }
    }

    private static async Task<OrderForm> SavedOrderAsync(OrdersState view, string number, params (int ProductId, decimal Quantity)[] lines)
    {
        var form = await NewOrderAsync(view);
        await FillAsync(form, number, lines);
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        await SettledChecksAsync(form, () => form.Checks.Count > 0);
        return form;
    }

    private static Task SettledChecksAsync(OrderForm form, Func<bool> done) =>
        Settle.UntilAsync(form, done, () => $"the checks: {string.Join(" | ", form.Checks.Select(c => c.Text))} {form.ErrorMessage}");
}
