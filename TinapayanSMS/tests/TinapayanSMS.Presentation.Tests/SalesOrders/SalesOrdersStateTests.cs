using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.SalesOrders;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.SalesOrders;

/// <summary>
/// The Sales Orders view: a new order taken today at Settings → Sales and Dates' rates, its customer bringing their terms and prices,
/// its totals as it's typed, saved, confirmed, cancelled with the reason, and copied to a new draft.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SalesOrdersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    // Monday 7 December 2026, 9:00 AM.
    private static readonly DateTime Now = new(2026, 12, 7, 9, 0, 0);

    [Test]
    public Task A_new_order_is_taken_today_for_tomorrow_at_the_settings_rates() => UiThread.RunAsync(async () =>
    {
        await new SalesSettingsRepository(CreateDbContextFactory()).SetAsync(new SalesSettings { VatPercent = 12m, ScPwdDiscountPercent = 20m }, Cancellation);
        var (view, _) = await BusinessAsync();

        var form = view.Form!;

        (form.TabTitle, form.Status, form.OrderDate, form.NeededOn, form.VatPercent, form.ScPwdDiscountPercent).Should().Be(
            ("New sales order", SalesOrderStatus.Draft, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), 12m, 20m));
        form.HasUnsavedChanges.Should().BeFalse();
    });

    [Test]
    public Task Picking_the_customer_brings_their_terms_and_prices_every_line_at_their_price_as_one_undo_step() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        await AddAsync(form, business.Pandesal, 100m);
        form.Lines.Single().UnitPrice.Should().Be(5m, "the list price, with no customer yet");

        ((IUndoRecorder)form).AsUndoStep(() => form.PickCustomer(view.CustomerOf(business.Business.Id)));

        (form.WithholdingTaxPercent, form.Lines.Single().UnitPrice).Should().Be((1m, 4.5m));
        form.Totals.TotalAmount.Should().Be(450m);
        form.Totals.AmountDue.Should().Be(445.98m, "1% of 401.79 net of VAT is 4.02");
        await form.UndoCommand.ExecuteAsync();
        (form.CustomerId, form.WithholdingTaxPercent, form.Lines.Single().UnitPrice).Should().Be(((int?)null, 0m, 5m));
    });

    [Test]
    public Task A_name_typed_that_isnt_a_customer_is_added_with_the_kind_asked_and_picked() => UiThread.RunAsync(async () =>
    {
        var (view, _) = await BusinessAsync();
        var form = view.Form!;
        ChoicePromptRequest? asked = null;
        using var answer = form.AskChoice.RegisterHandler(ask =>
        {
            asked = ask.Input;
            ask.SetOutput(new ChoicePromptResult("Lito's Carinderia ", 0));
        });

        form.CustomerPicker.Begin();
        form.CustomerSearchText = "lito's carinderia";
        await form.CustomerPicker.CommitAsync();

        (asked?.Title, asked?.InitialValue, asked?.Choices[0]).Should().Be(("New Customer", "lito's carinderia", "Business"));
        var added = form.EditingCustomer;
        (added?.Code, added?.Name, added?.Kind, added?.VatTreatment, added?.WithholdingTaxPercent).Should().Be(
            ("C-0003", "Lito's Carinderia", CustomerKind.Business, VatTreatment.Regular, 0m), "the business's customers are C-0001 and C-0002");
        (form.SuccessMessage, form.CustomerSearchText).Should().Be(("Lito's Carinderia was added.", "Lito's Carinderia"));
        view.Customers.Select(c => c.Name).Should().Contain("Lito's Carinderia");
        (await new CustomerRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Should().HaveCount(3);
    });

    [Test]
    public Task A_new_customer_cancelled_adds_no_one_and_keeps_the_customer_picked_before() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Business.Id));
        using var answer = form.AskChoice.RegisterHandler(ask => ask.SetOutput(null));

        form.CustomerPicker.Begin();
        form.CustomerSearchText = "Someone New";
        await form.CustomerPicker.CommitAsync();

        (form.CustomerId, form.CustomerSearchText).Should().Be((business.Business.Id, "Kainan sa Kanto"));
        (await new CustomerRepository(CreateDbContextFactory()).GetAllAsync(Cancellation)).Should().HaveCount(2);
    });

    [Test]
    public Task A_senior_citizens_line_takes_their_discount_and_the_order_saves_with_their_card() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Senior.Id));
        await AddAsync(form, business.Ensaymada, 2m);

        form.Lines.Single().IsScPwd = true;

        form.Lines.Single().Amount.Should().Be(50m, "70.00 / 1.12 = 62.50, less 20%");
        (form.ScPwdKind, form.ScPwdName, form.ScPwdIdNumber).Should().Be((ScPwdKind.SeniorCitizen, "Nena Cruz", "SC-12345"));
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (form.TabTitle, form.SuccessMessage).Should().Be(("Draft for Nena Cruz", "The draft for Nena Cruz was saved."), "a draft takes its number only as it is confirmed");
        form.Totals.VatExemptSales.Should().Be(50m);
    });

    [Test]
    public Task A_confirmed_order_is_fixed_and_a_cancel_asks_the_reason() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Business.Id));
        await AddAsync(form, business.Pandesal, 100m);

        await form.ConfirmCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.CanEdit, form.HasUnsavedChanges).Should().Be((SalesOrderStatus.Confirmed, false, false));
        form.SuccessMessage.Should().Be("Order SO-2026-0001 was confirmed. Available to Production.");
        (form.StatusText, form.StatusTone).Should().Be(("Confirmed", FormTone.Open));
        form.StatusDetail.Should().StartWith("12/07/2026");
        form.SelectedLine = form.Lines.Single();
        form.RemoveLineCommand.CanExecute().Should().BeFalse("a confirmed order's lines are fixed");

        using var asking = form.AskText.RegisterHandler(ask => ask.SetOutput("The customer called it off"));
        await form.CancelOrderCommand.ExecuteAsync();

        form.Status.Should().Be(SalesOrderStatus.Cancelled);
        (form.StatusText, form.StatusTone).Should().Be(("Cancelled", FormTone.Cancelled));
        form.StatusDetail.Should().EndWith(": The customer called it off");
    });

    [Test]
    public Task Copy_to_new_makes_a_draft_with_the_orders_customer_and_lines_ready_to_save() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Business.Id));
        await AddAsync(form, business.Pandesal, 100m);
        await form.ConfirmCommand.ExecuteAsync();

        await form.CopyCommand.ExecuteAsync();

        var copy = view.Form!;
        (copy.EditingId, copy.Status, copy.CustomerId, copy.HasUnsavedChanges).Should().Be((0, SalesOrderStatus.Draft, (int?)business.Business.Id, true));
        copy.Lines.Select(l => (l.ProductName, l.Quantity, l.UnitPrice)).Should().Equal(("Pandesal", 100m, 4.5m));
    });

    [Test]
    public Task A_line_typed_into_the_table_takes_the_customers_price_and_one_with_no_product_isnt_saved() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Business.Id));

        // The add row, its product picked first: the customer's price, and a quantity of 1 to start.
        var pandesal = await TypeLineAsync(form, line => line.Pick(form.ProductChoices.Single(p => p.Id == business.Pandesal.Id)));
        var picked = (pandesal.ProductCode, pandesal.Unit, pandesal.UnitPrice, pandesal.Quantity, pandesal.Amount);
        // Another, a quantity typed before any product.
        await TypeLineAsync(form, line => line.Quantity = 3m);
        var warned = form.Warnings.ToList();
        await form.SaveCommand.ExecuteAsync();

        picked.Should().Be(("PAN-001", "pc", 4.5m, 1m, 4.5m));
        warned.Should().Contain(w => w.StartsWith("A line has no product.", StringComparison.Ordinal));
        form.ErrorMessage.Should().BeNull();
        form.Lines.Select(l => (l.ProductName, l.Quantity)).Should().Equal(("Pandesal", 1m));
        form.Totals.TotalAmount.Should().Be(4.5m);
    });

    [Test]
    public Task Picking_another_product_for_a_line_prices_it_afresh_and_keeps_its_quantity() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Business.Id));
        var line = await AddAsync(form, business.Pandesal, 12m);
        line.UnitPrice = 4m;

        line.Pick(form.ProductChoices.Single(p => p.Id == business.Pandesal.Id));
        var samePicked = line.UnitPrice;
        line.Pick(form.ProductChoices.Single(p => p.Id == business.Ensaymada.Id));

        samePicked.Should().Be(4m, "the same product again leaves the price typed over it");
        (line.ProductName, line.ProductCode, line.Quantity, line.UnitPrice).Should().Be(("Ensaymada", "PAS-001", 12m, 35m));
        form.Totals.GrossAmount.Should().Be(420m);
    });

    [Test]
    public Task Lines_dragged_into_another_order_are_saved_in_it() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var form = view.Form!;
        form.PickCustomer(view.CustomerOf(business.Business.Id));
        await AddAsync(form, business.Pandesal, 10m);
        await AddAsync(form, business.Ensaymada, 2m);

        form.Lines.Move(1, 0);
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        form.Lines.Select(l => l.ProductName).Should().Equal("Ensaymada", "Pandesal");
    });

    [Test]
    public Task Print_asks_for_the_order_as_saved_and_waits_for_changes_to_be_saved_first() => UiThread.RunAsync(async () =>
    {
        var (view, business) = await BusinessAsync();
        var asked = new List<SalesOrderPrintout>();
        using var printing = view.PrintRequests.Subscribe(asked.Add);
        var form = view.Form!;
        view.PrintCommand.CanExecute().Should().BeFalse("a new order is not saved yet");
        form.PickCustomer(view.CustomerOf(business.Business.Id));
        await AddAsync(form, business.Pandesal, 100m);
        await form.ConfirmCommand.ExecuteAsync();

        await view.PrintCommand.ExecuteAsync();
        form.Notes = "Ring twice";
        var withChanges = view.PrintCommand.CanExecute();
        await form.SaveCommand.ExecuteAsync();
        await form.PrintCommand.ExecuteAsync();

        withChanges.Should().BeFalse("what is typed is not on the order yet");
        asked.Select(p => (p.Number, p.HasSlip, p.Order.Notes, p.PrintedAt)).Should().Equal(("SO-2026-0001", true, null, Now), ("SO-2026-0001", true, "Ring twice", Now));
        asked[1].Order.Totals.AmountDue.Should().Be(445.98m);
        asked[1].Order.Lines.Single().Amount.Should().Be(450m);
    });

    private async Task<(SalesOrdersState View, (Product Pandesal, Product Ensaymada, Customer Business, Customer Senior) Business)> BusinessAsync()
    {
        var business = await AddBusinessAsync();
        var factory = CreateDbContextFactory();
        var clock = new TestClock(Now);
        var view = new SalesOrdersState(
            new SalesOrderRepository(factory, clock), new CustomerRepository(factory), new ProductRepository(factory), new SalesSettingsRepository(factory), clock,
            new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(view, () => view.Customers.Count == 2);
        return (view, business);
    }

    /// <summary>A line typed into the table's add row: <paramref name="product"/> picked in its first cell, then its quantity.</summary>
    private static Task<SalesOrderLineRow> AddAsync(SalesOrderForm form, Product product, decimal quantity) =>
        TypeLineAsync(form, line =>
        {
            line.Pick(form.ProductChoices.Single(p => p.Id == product.Id));
            line.Quantity = quantity;
        });

    /// <summary>
    /// The table's add row typed into as <paramref name="type"/> says, as LineGrid has it: the add row is a blank line
    /// (NewLine), which joins the lines the moment anything is typed into it.
    /// </summary>
    private static async Task<SalesOrderLineRow> TypeLineAsync(SalesOrderForm form, Action<SalesOrderLineRow> type)
    {
        var line = form.NewLine();
        var joined = false;
        line.PropertyChanged += (_, _) =>
        {
            if (!joined)
            {
                joined = true;
                form.Lines.Add(line);
            }
        };
        type(line);
        await form.WhenIdleAsync();
        form.ErrorMessage.Should().BeNull();
        return line;
    }
}
