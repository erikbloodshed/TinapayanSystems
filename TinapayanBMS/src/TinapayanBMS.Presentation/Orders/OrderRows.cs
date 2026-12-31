using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Presentation.Orders;

/// <summary>An order's line as the form holds it: a product and how many, the quantity typed into its cell.</summary>
public sealed class OrderLineRow(int productId, string productName, decimal quantity, Action changed) : ObservableState
{
    public int ProductId { get; } = productId;

    public string ProductName { get; } = productName;

    private decimal _quantity = quantity;

    public decimal Quantity
    {
        get => _quantity;
        set
        {
            if (RaiseAndSetIfChanged(ref _quantity, value))
            {
                changed();
            }
        }
    }
}

/// <summary>An order's line as an undo step keeps it.</summary>
public readonly record struct OrderLineSnapshot(int ProductId, string ProductName, decimal Quantity);

/// <summary>A choice on one of the form's pickers: its value and its words.</summary>
public sealed record OrderChoice<T>(T Value, string Text);

/// <summary>A product on an acceptance, with what the customer is told about it.</summary>
/// <param name="Instructions">QA's storage and consume-by instruction for a high-risk product; null for any other.</param>
public sealed record OrderPrintLine(string Product, decimal Quantity, string? Instructions);

/// <summary>
/// What goes to the Main Store about an order (SOP-PRD-001, step 4), on paper or as a PDF: the written acceptance (what's
/// accepted, when, and for a high-risk product QA's storage and consume-by instructions), or the notice that it isn't
/// accepted, with the reason.
/// </summary>
public sealed record OrderPrintout(
    bool IsAccepted,
    string OrderNumber,
    string Kind,
    string Store,
    string? Customer,
    string Needed,
    string Fulfillment,
    IReadOnlyList<OrderPrintLine> Lines,
    string? QaConditions,
    string? Reason,
    DateTime DecidedAt,
    DateTime PrintedAt)
{
    public string Title => IsAccepted ? "Order Accepted" : "Order Not Accepted";
}

/// <summary>How the screens write an order's kind, its fulfillment, its status and its date.</summary>
public static class OrderText
{
    public static IReadOnlyList<OrderChoice<OrderKind>> Kinds { get; } =
    [
        new(OrderKind.SalesOrder, "Sales Order"),
        new(OrderKind.Replenishment, "Replenishment"),
    ];

    public static IReadOnlyList<OrderChoice<Fulfillment>> Fulfillments { get; } =
    [
        new(Fulfillment.Pickup, "Pickup"),
        new(Fulfillment.Delivery, "Delivery"),
    ];

    public static IReadOnlyList<OrderChoice<QaDecision>> QaDecisions { get; } =
    [
        new(QaDecision.None, "Not decided"),
        new(QaDecision.Accept, "Accept"),
        new(QaDecision.AcceptWithConditions, "Accept with conditions"),
        new(QaDecision.Decline, "Decline"),
    ];

    public static string KindOf(OrderKind kind) => kind == OrderKind.SalesOrder ? "Sales Order" : "Replenishment";

    public static string FulfillmentOf(Fulfillment fulfillment) => fulfillment == Fulfillment.Pickup ? "Pickup" : "Delivery";

    /// <summary>"Received", "Awaiting answer", "Accepted", "Not accepted", "Replaced", "Released".</summary>
    public static string StatusOf(OrderStatus status) => status switch
    {
        OrderStatus.AwaitingAnswer => "Awaiting answer",
        OrderStatus.NotAccepted => "Not accepted",
        _ => status.ToString(),
    };

    /// <summary>What a status comes to: its badge's colour.</summary>
    public static FormTone ToneOf(OrderStatus status) => status switch
    {
        OrderStatus.AwaitingAnswer => FormTone.Partial,
        OrderStatus.Accepted => FormTone.Open,
        OrderStatus.Released => FormTone.Done,
        OrderStatus.NotAccepted or OrderStatus.Replaced => FormTone.Cancelled,
        _ => FormTone.Draft,
    };

    /// <summary>"Sat 5 Dec 2026, 8:00 AM", or the day alone with no time.</summary>
    public static string NeededText(DateOnly on, TimeOnly? at) =>
        on.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture) + (at is { } time ? ", " + time.ToString("h:mm tt", CultureInfo.CurrentCulture) : string.Empty);

    /// <summary>The product's lines of an acceptance, with each high-risk product's instructions from its rule.</summary>
    internal static IReadOnlyList<OrderPrintLine> PrintLines(IEnumerable<OrderLineRow> lines, IReadOnlyDictionary<int, ProductRule> rules) =>
    [
        .. lines.Select(l => new OrderPrintLine(
            l.ProductName,
            l.Quantity,
            rules.GetValueOrDefault(l.ProductId) is { IsHighRisk: true } rule ? Instructions(rule) : null)),
    ];

    private static string? Instructions(ProductRule rule)
    {
        string?[] parts = [rule.StorageInstructions, rule.HoldingTemperature is { } held ? $"Hold at {held}." : null];
        var text = string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return text.Length == 0 ? null : text;
    }
}
