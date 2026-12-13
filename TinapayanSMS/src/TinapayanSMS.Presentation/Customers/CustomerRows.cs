using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.Customers;

/// <summary>
/// A customer's own price for a product, as the form holds it, typed straight into the prices' table as an order's lines
/// are: the product picked in its first cell (<see cref="Pick"/>), the line starting at its list price, then the price
/// typed into its cell. The table's add row is a blank one (<see cref="CustomerForm.NewPrice"/>), a line once its product
/// is picked.
/// </summary>
/// <param name="price">The price as saved, or as an undo puts it back; <see cref="CustomerPriceSnapshot.Blank"/> for the add row.</param>
/// <param name="prices">What the line asks of its form: the products by id, whether a product may be priced here, and to note a change.</param>
public sealed class CustomerPriceRow(CustomerPriceSnapshot price, CustomerPriceRow.IForm prices) : ObservableState
{
    /// <summary>What a price line asks of the form it's on.</summary>
    public interface IForm
    {
        /// <summary>A product by its id, as the screen read the products; null for one no longer there.</summary>
        Product? ProductOf(int productId);

        /// <summary>
        /// Whether <paramref name="row"/> may be <paramref name="product"/>'s price: not when another line is, a customer
        /// having one price a product (that line is picked instead).
        /// </summary>
        bool MayPrice(CustomerPriceRow row, Product product);

        /// <summary>A line changed.</summary>
        void PriceChanged();
    }

    /// <summary>The product's id; 0 while none is picked.</summary>
    public int ProductId { get; private set; } = price.ProductId;

    public string ProductCode { get; private set; } = price.ProductCode;

    public string ProductName { get; private set; } = price.ProductName;

    /// <summary>The product's own price, for comparison.</summary>
    public decimal ListPrice { get; private set; } = price.ListPrice;

    /// <summary>Whether a product is picked: until one is, there's no price to type.</summary>
    public bool HasProduct => ProductId != 0;

    /// <summary>The product as the screen has it, for the first cell's picker; null while none is picked.</summary>
    public Product? Product => HasProduct ? prices.ProductOf(ProductId) : null;

    /// <summary>
    /// The product picked in the first cell: the line becomes its price, starting at its list price. Refused for a product
    /// another line prices already (the form picks that line); the same product again changes nothing.
    /// </summary>
    public void Pick(Product? product)
    {
        if (product is null || product.Id == ProductId || !prices.MayPrice(this, product))
        {
            return;
        }

        ProductId = product.Id;
        ProductCode = product.Code;
        ProductName = product.Name;
        ListPrice = product.Price;
        _price = product.Price;
        foreach (var name in (string[])[
            nameof(ProductId), nameof(ProductCode), nameof(ProductName), nameof(ListPrice), nameof(HasProduct), nameof(Product),
            nameof(Price), nameof(Difference)])
        {
            RaisePropertyChanged(name);
        }

        prices.PriceChanged();
    }

    private decimal _price = price.Price;

    /// <summary>The customer's price, VAT included when the product is VATable.</summary>
    public decimal Price
    {
        get => _price;
        set
        {
            if (RaiseAndSetIfChanged(ref _price, value))
            {
                RaisePropertyChanged(nameof(Difference));
                prices.PriceChanged();
            }
        }
    }

    /// <summary>The customer's price over the product's, as a percent: -10 for a tenth off.</summary>
    public decimal? Difference => ListPrice == 0m ? null : Math.Round((Price - ListPrice) / ListPrice * 100m, 1, MidpointRounding.AwayFromZero);
}

/// <summary>A customer's price as an undo step keeps it.</summary>
public readonly record struct CustomerPriceSnapshot(int ProductId, string ProductCode, string ProductName, decimal ListPrice, decimal Price)
{
    /// <summary>The table's add row as it starts: no product, no price.</summary>
    public static CustomerPriceSnapshot Blank { get; } = new(0, string.Empty, string.Empty, 0m, 0m);
}

/// <summary>How the screens write a customer's kind, VAT treatment and discount card.</summary>
public static class CustomerText
{
    public static IReadOnlyList<Choice<CustomerKind>> Kinds { get; } =
    [
        new(CustomerKind.Business, "Business"),
        new(CustomerKind.Individual, "Individual"),
    ];

    public static IReadOnlyList<Choice<VatTreatment>> VatTreatments { get; } =
    [
        new(VatTreatment.Regular, "Regular (VATable)"),
        new(VatTreatment.ZeroRated, "Zero-rated"),
        new(VatTreatment.Exempt, "VAT-exempt"),
    ];

    /// <summary>The cards, and none: a customer's is null for none.</summary>
    public static IReadOnlyList<Choice<ScPwdKind?>> ScPwdKinds { get; } =
    [
        new(null, "None"),
        new(ScPwdKind.SeniorCitizen, "Senior Citizen"),
        new(ScPwdKind.Pwd, "PWD"),
    ];

    public static string VatTreatmentOf(VatTreatment treatment) => VatTreatments.First(t => t.Value == treatment).Text;

    public static string ScPwdKindOf(ScPwdKind? kind) => ScPwdKinds.First(k => k.Value == kind).Text;

    /// <summary>"Cash on delivery", "30 days".</summary>
    public static string TermsOf(int days) => days == 0 ? "Cash on delivery" : days == 1 ? "1 day" : $"{days} days";
}
