using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.Customers;

/// <summary>A customer's own price for a product, as the form holds it: the price typed into its cell.</summary>
public sealed class CustomerPriceRow(int productId, string productCode, string productName, decimal listPrice, decimal price, Action changed) : ObservableState
{
    public int ProductId { get; } = productId;

    public string ProductCode { get; } = productCode;

    public string ProductName { get; } = productName;

    /// <summary>The product's own price, for comparison.</summary>
    public decimal ListPrice { get; } = listPrice;

    private decimal _price = price;

    /// <summary>The customer's price, VAT included when the product is VATable.</summary>
    public decimal Price
    {
        get => _price;
        set
        {
            if (RaiseAndSetIfChanged(ref _price, value))
            {
                RaisePropertyChanged(nameof(Difference));
                changed();
            }
        }
    }

    /// <summary>The customer's price over the product's, as a percent: -10 for a tenth off.</summary>
    public decimal? Difference => ListPrice == 0m ? null : Math.Round((Price - ListPrice) / ListPrice * 100m, 1, MidpointRounding.AwayFromZero);
}

/// <summary>A customer's price as an undo step keeps it.</summary>
public readonly record struct CustomerPriceSnapshot(int ProductId, string ProductCode, string ProductName, decimal ListPrice, decimal Price);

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
