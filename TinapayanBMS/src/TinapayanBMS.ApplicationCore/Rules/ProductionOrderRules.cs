using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// What an order in the Order Register must hold before it's saved, whatever its status: a store and its number, a
/// customer on a Sales Order, a date, lines with products and quantities, and what its status needs (a reason when it's
/// not accepted, the alternative while the answer is awaited, who decided for QA).
/// </summary>
public static class ProductionOrderRules
{
    /// <summary>Trims its text and refuses what isn't allowed.</summary>
    public static void EnsureValid(ProductionOrder order)
    {
        order.OrderNumber = order.OrderNumber.Trim();
        order.CustomerName = Trimmed(order.CustomerName);
        order.AlternativeOffered = Trimmed(order.AlternativeOffered);
        order.NotAcceptedReason = Trimmed(order.NotAcceptedReason);
        order.QaConditions = Trimmed(order.QaConditions);
        order.QaDecidedBy = Trimmed(order.QaDecidedBy);
        order.Notes = Trimmed(order.Notes);

        if (order.StoreId <= 0)
        {
            throw new BusinessRuleException("Select the store the order came from.");
        }

        if (order.OrderNumber.Length == 0)
        {
            throw new BusinessRuleException("Give the order's number, as the store wrote it.");
        }

        if (order.OrderNumber.Length > ProductionOrder.OrderNumberMaxLength)
        {
            throw new BusinessRuleException($"Keep the order number to {ProductionOrder.OrderNumberMaxLength} characters.");
        }

        if (order.Kind == OrderKind.SalesOrder && order.CustomerName is null)
        {
            throw new BusinessRuleException("Give the customer's name: a Sales Order is a customer's.");
        }

        EnsureLength(order.CustomerName, ProductionOrder.NameMaxLength, "the customer's name");
        EnsureLength(order.AlternativeOffered, ProductionOrder.TextMaxLength, "the alternative");
        EnsureLength(order.NotAcceptedReason, ProductionOrder.TextMaxLength, "the reason");
        EnsureLength(order.QaConditions, ProductionOrder.TextMaxLength, "QA's conditions");
        EnsureLength(order.QaDecidedBy, ProductionOrder.NameMaxLength, "who decided for QA");
        EnsureLength(order.Notes, ProductionOrder.TextMaxLength, "the notes");

        foreach (var line in order.Lines)
        {
            if (line.ProductId <= 0)
            {
                throw new BusinessRuleException("Each line needs a product.");
            }

            if (line.Quantity <= 0m)
            {
                throw new BusinessRuleException($"{line.ProductName}'s quantity must be more than 0.");
            }
        }

        if (order.Status != OrderStatus.Received && order.Status != OrderStatus.NotAccepted && order.Lines.Count == 0)
        {
            throw new BusinessRuleException("Add the products ordered.");
        }

        if (order.Status == OrderStatus.NotAccepted && order.NotAcceptedReason is null)
        {
            throw new BusinessRuleException("Specify why the order is not accepted: it stays in the register with its reason.");
        }

        if (order.Status == OrderStatus.AwaitingAnswer && order.AlternativeOffered is null)
        {
            throw new BusinessRuleException("Specify what alternative was offered.");
        }

        if (order.QaDecision != QaDecision.None && order.QaDecidedBy is null)
        {
            throw new BusinessRuleException("Specify who in QA decided.");
        }

        if (order.QaDecision == QaDecision.AcceptWithConditions && order.QaConditions is null)
        {
            throw new BusinessRuleException("Write QA's conditions: a later production time, a split delivery, a smaller quantity, chilled transport.");
        }
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void EnsureLength(string? text, int max, string what)
    {
        if (text?.Length > max)
        {
            throw new BusinessRuleException($"Keep {what} to {max} characters.");
        }
    }
}
