using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class ProductionOrderRulesTests
{
    [Test]
    public void Its_text_is_trimmed_and_blank_text_is_none()
    {
        var order = Order();
        order.OrderNumber = "  SO-12 ";
        order.CustomerName = " Maria Santos ";
        order.Notes = "   ";

        ProductionOrderRules.EnsureValid(order);

        order.OrderNumber.Should().Be("SO-12");
        order.CustomerName.Should().Be("Maria Santos");
        order.Notes.Should().BeNull();
    }

    [Test]
    public void A_sales_order_needs_its_customer()
    {
        var order = Order();
        order.CustomerName = " ";

        var refused = () => ProductionOrderRules.EnsureValid(order);

        refused.Should().Throw<BusinessRuleException>().WithMessage("Give the customer's name: a Sales Order is a customer's.");
    }

    [Test]
    public void A_replenishment_needs_no_customer()
    {
        var order = Order();
        order.Kind = OrderKind.Replenishment;
        order.CustomerName = null;

        var valid = () => ProductionOrderRules.EnsureValid(order);

        valid.Should().NotThrow();
    }

    [Test]
    public void What_each_status_needs_is_asked_for()
    {
        var notAccepted = Order();
        notAccepted.Status = OrderStatus.NotAccepted;
        var awaiting = Order();
        awaiting.Status = OrderStatus.AwaitingAnswer;
        var conditions = Order();
        conditions.QaDecision = QaDecision.AcceptWithConditions;
        conditions.QaDecidedBy = "Ana";
        var decidedBy = Order();
        decidedBy.QaDecision = QaDecision.Accept;

        ((Action)(() => ProductionOrderRules.EnsureValid(notAccepted))).Should().Throw<BusinessRuleException>()
            .WithMessage("Specify why the order is not accepted: it stays in the register with its reason.");
        ((Action)(() => ProductionOrderRules.EnsureValid(awaiting))).Should().Throw<BusinessRuleException>()
            .WithMessage("Specify what alternative was offered.");
        ((Action)(() => ProductionOrderRules.EnsureValid(conditions))).Should().Throw<BusinessRuleException>()
            .WithMessage("Write QA's conditions*");
        ((Action)(() => ProductionOrderRules.EnsureValid(decidedBy))).Should().Throw<BusinessRuleException>()
            .WithMessage("Specify who in QA decided.");
    }

    [Test]
    public void A_store_a_number_and_quantities_are_needed()
    {
        var noStore = Order();
        noStore.StoreId = 0;
        var noNumber = Order();
        noNumber.OrderNumber = " ";
        var noQuantity = Order();
        noQuantity.Lines[0].Quantity = 0m;

        ((Action)(() => ProductionOrderRules.EnsureValid(noStore))).Should().Throw<BusinessRuleException>().WithMessage("Select the store the order came from.");
        ((Action)(() => ProductionOrderRules.EnsureValid(noNumber))).Should().Throw<BusinessRuleException>().WithMessage("Give the order's number, as the store wrote it.");
        ((Action)(() => ProductionOrderRules.EnsureValid(noQuantity))).Should().Throw<BusinessRuleException>().WithMessage("Ube Roll's quantity must be more than 0.");
    }

    [Test]
    public void A_received_order_may_have_no_lines_yet_but_an_accepted_one_may_not()
    {
        var received = Order();
        received.Lines.Clear();
        var accepted = Order();
        accepted.Lines.Clear();
        accepted.Status = OrderStatus.Accepted;

        ((Action)(() => ProductionOrderRules.EnsureValid(received))).Should().NotThrow();
        ((Action)(() => ProductionOrderRules.EnsureValid(accepted))).Should().Throw<BusinessRuleException>().WithMessage("Add the products ordered.");
    }

    private static ProductionOrder Order() => new()
    {
        Kind = OrderKind.SalesOrder,
        StoreId = 1,
        OrderNumber = "SO-12",
        CustomerName = "Maria Santos",
        ReceivedAt = new DateTime(2026, 11, 30, 9, 0, 0),
        NeededOn = new DateOnly(2026, 12, 5),
        Lines = [new ProductionOrderLine { ProductId = 1, ProductName = "Ube Roll", Quantity = 40m }],
    };
}
