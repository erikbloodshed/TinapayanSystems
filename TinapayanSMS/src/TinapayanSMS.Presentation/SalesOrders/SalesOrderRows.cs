using System.Globalization;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>
/// A sales order's line as the form holds it: the product as it was added, and its quantity, price, discount and whether
/// it's the Senior Citizen's or PWD's, each typed into its cell. <see cref="Amount"/> is what it comes to, worked out by the
/// form.
/// </summary>
public sealed class SalesOrderLineRow(SalesOrderLineSnapshot line, Action changed) : ObservableState
{
    public int ProductId { get; } = line.ProductId;

    public string ProductCode { get; } = line.ProductCode;

    public string ProductName { get; } = line.ProductName;

    public string Unit { get; } = line.Unit;

    public int? RmsProductId { get; } = line.RmsProductId;

    public bool IsVatable { get; } = line.IsVatable;

    private decimal _quantity = line.Quantity;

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

    private decimal _unitPrice = line.UnitPrice;

    /// <summary>A unit's price, VAT included when VATable.</summary>
    public decimal UnitPrice
    {
        get => _unitPrice;
        set
        {
            if (RaiseAndSetIfChanged(ref _unitPrice, value))
            {
                changed();
            }
        }
    }

    private decimal _discountPercent = line.DiscountPercent;

    public decimal DiscountPercent
    {
        get => _discountPercent;
        set
        {
            if (RaiseAndSetIfChanged(ref _discountPercent, value))
            {
                changed();
            }
        }
    }

    private bool _isScPwd = line.IsScPwd;

    /// <summary>For the Senior Citizen or PWD on the order: VAT-exempt, with their discount and no other.</summary>
    public bool IsScPwd
    {
        get => _isScPwd;
        set
        {
            if (RaiseAndSetIfChanged(ref _isScPwd, value))
            {
                changed();
            }
        }
    }

    private decimal _amount;

    /// <summary>What the line comes to after its discounts, as the form worked it out.</summary>
    public decimal Amount
    {
        get => _amount;
        internal set => RaiseAndSetIfChanged(ref _amount, value);
    }

    internal SalesOrderLineSnapshot Snapshot() =>
        new(ProductId, ProductCode, ProductName, Unit, RmsProductId, IsVatable, Quantity, UnitPrice, DiscountPercent, IsScPwd);
}

/// <summary>A sales order's line as an undo step keeps it.</summary>
public readonly record struct SalesOrderLineSnapshot(
    int ProductId,
    string ProductCode,
    string ProductName,
    string Unit,
    int? RmsProductId,
    bool IsVatable,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPercent,
    bool IsScPwd);

/// <summary>How the screens write an order's status, its fulfillment and its dates.</summary>
public static class SalesOrderText
{
    public static IReadOnlyList<Choice<Fulfillment>> Fulfillments { get; } =
    [
        new(Fulfillment.Pickup, "Pickup"),
        new(Fulfillment.Delivery, "Delivery"),
    ];

    /// <summary>What a draft is called where an order's number would be: it takes one only as it's confirmed.</summary>
    public const string Draft = "Draft";

    public static string StatusOf(SalesOrderStatus status) => status.ToString();

    /// <summary>An order's title: its number, or "Draft for Nena Cruz" while it has none.</summary>
    public static string TitleOf(string? number, string? customerName) =>
        number ?? (string.IsNullOrWhiteSpace(customerName) ? Draft : $"Draft for {customerName}");

    /// <summary>An order as a sentence names it: "order SO-2026-0001", or "the draft for Nena Cruz" while it has no number.</summary>
    public static string NameOf(string? number, string? customerName) =>
        number is not null ? $"order {number}" : string.IsNullOrWhiteSpace(customerName) ? "the draft" : $"the draft for {customerName}";

    /// <summary>"Sat 5 Dec 2026, 8:00 AM", or the day alone with no time.</summary>
    public static string DayText(DateOnly on, TimeOnly? at = null) =>
        on.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture) + (at is { } time ? ", " + time.ToString("h:mm tt", CultureInfo.CurrentCulture) : string.Empty);

    /// <summary>"Sat 5 Dec 2026, 8:00 AM" for a moment.</summary>
    public static string Stamp(DateTime? at) => at is { } time ? DayText(DateOnly.FromDateTime(time), TimeOnly.FromDateTime(time)) : string.Empty;

    /// <summary>Money as the screens show it: "1,250.00".</summary>
    public static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);
}
