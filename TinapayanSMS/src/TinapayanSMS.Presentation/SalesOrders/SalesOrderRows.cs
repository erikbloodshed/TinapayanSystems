using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>
/// A sales order's line as the form holds it, typed straight into the lines' table as a sub-recipe's ingredients are in
/// TinapayanRMS: its product, picked in its first cell (<see cref="Pick"/>), which brings its code, name, unit and VAT
/// with the customer's price for it; and its quantity, price, discount and whether it's the Senior Citizen's or PWD's,
/// each typed into its cell. The table's add row is a blank one (<see cref="SalesOrderForm.NewLine"/>), a line the moment
/// anything is typed into it; one with no product yet isn't saved. <see cref="Amount"/> is what it comes to, worked out by
/// the form.
/// </summary>
/// <param name="line">The line as saved, or as an undo puts it back; <see cref="SalesOrderLineSnapshot.Blank"/> for the add row.</param>
/// <param name="lines">What the line asks of its form: the products by id, the customer's price, and to work the order out again.</param>
public sealed class SalesOrderLineRow(SalesOrderLineSnapshot line, SalesOrderLineRow.IForm lines) : ObservableState
{
    /// <summary>What a line asks of the form it's on.</summary>
    public interface IForm
    {
        /// <summary>A product by its id, as the screen read the products; null for one no longer there.</summary>
        Product? ProductOf(int productId);

        /// <summary>What the order's customer pays for one of <paramref name="product"/>: their own price, or the list price.</summary>
        decimal PriceOf(Product product);

        /// <summary>A line changed: the order is worked out again.</summary>
        void LineChanged();
    }

    /// <summary>The product's id; 0 while none is picked.</summary>
    public int ProductId { get; private set; } = line.ProductId;

    public string ProductCode { get; private set; } = line.ProductCode;

    public string ProductName { get; private set; } = line.ProductName;

    public string Unit { get; private set; } = line.Unit;

    public int? RmsProductId { get; private set; } = line.RmsProductId;

    public bool IsVatable { get; private set; } = line.IsVatable;

    /// <summary>Whether a product is picked: a line with none isn't saved.</summary>
    public bool HasProduct => ProductId != 0;

    /// <summary>The product as the screen has it, for the first cell's picker; null while none is picked.</summary>
    public Product? Product => HasProduct ? lines.ProductOf(ProductId) : null;

    /// <summary>
    /// The product picked in the first cell: its code, name, unit, TinapayanRMS id and VAT come with it, at the customer's
    /// price for it, and a line with no quantity yet takes 1. The same product again changes nothing, so a price typed
    /// over stays.
    /// </summary>
    public void Pick(Product? product)
    {
        if (product is null || product.Id == ProductId)
        {
            return;
        }

        ProductId = product.Id;
        ProductCode = product.Code;
        ProductName = product.Name;
        Unit = product.Unit;
        RmsProductId = product.RmsProductId;
        IsVatable = product.IsVatable;
        _unitPrice = lines.PriceOf(product);
        if (_quantity == 0m)
        {
            _quantity = 1m;
        }

        foreach (var name in (string[])[
            nameof(ProductId), nameof(ProductCode), nameof(ProductName), nameof(Unit), nameof(RmsProductId), nameof(IsVatable),
            nameof(HasProduct), nameof(Product), nameof(UnitPrice), nameof(Quantity)])
        {
            RaisePropertyChanged(name);
        }

        lines.LineChanged();
    }

    private decimal _quantity = line.Quantity;

    public decimal Quantity
    {
        get => _quantity;
        set
        {
            if (RaiseAndSetIfChanged(ref _quantity, value))
            {
                lines.LineChanged();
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
                lines.LineChanged();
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
                lines.LineChanged();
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
                lines.LineChanged();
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
    bool IsScPwd)
{
    /// <summary>The table's add row as it starts: no product, nothing typed.</summary>
    public static SalesOrderLineSnapshot Blank { get; } = new(0, string.Empty, string.Empty, string.Empty, null, true, 0m, 0m, 0m, false);
}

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

    /// <summary>What a status comes to: its badge's colour.</summary>
    public static FormTone ToneOf(SalesOrderStatus status) => status switch
    {
        SalesOrderStatus.Confirmed => FormTone.Open,
        SalesOrderStatus.Completed => FormTone.Done,
        SalesOrderStatus.Cancelled => FormTone.Cancelled,
        _ => FormTone.Draft,
    };

    /// <summary>An order's title: its number, or "Draft for Nena Cruz" while it has none.</summary>
    public static string TitleOf(string? number, string? customerName) =>
        number ?? (string.IsNullOrWhiteSpace(customerName) ? Draft : $"Draft for {customerName}");

    /// <summary>An order as a sentence names it: "order SO-2026-0001", or "the draft for Nena Cruz" while it has no number.</summary>
    public static string NameOf(string? number, string? customerName) =>
        number is not null ? $"order {number}" : string.IsNullOrWhiteSpace(customerName) ? "the draft" : $"the draft for {customerName}";

    /// <summary>"12/05/2026 8:00 AM", or the day alone with no time (<see cref="DateText"/>).</summary>
    public static string DayText(DateOnly on, TimeOnly? at = null) =>
        DateText.Of(on) + (at is { } time ? " " + time.ToString("h:mm tt", CultureInfo.CurrentCulture) : string.Empty);

    /// <summary>"12/05/2026 8:00 AM" for a moment.</summary>
    public static string Stamp(DateTime? at) => at is { } time ? DayText(DateOnly.FromDateTime(time), TimeOnly.FromDateTime(time)) : string.Empty;

    /// <summary>Money as the screens show it: "1,250.00".</summary>
    public static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);
}
