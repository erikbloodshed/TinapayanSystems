using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>What a product must hold to be saved, and the price a customer pays for it.</summary>
public static class ProductRules
{
    /// <summary>The folder a product with no category is filed in.</summary>
    public const string Uncategorized = "Uncategorized";

    public static void EnsureValid(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        CustomerRules.Require(product.Code, Product.CodeMaxLength, "The product's code");
        CustomerRules.Require(product.Name, Product.NameMaxLength, "The product's name");
        CustomerRules.Require(product.Unit, Product.UnitMaxLength, "The unit");
        CustomerRules.Limit(product.Category, Product.CategoryMaxLength, "The category");
        CustomerRules.Limit(product.Notes, Product.NotesMaxLength, "The notes");
        if (product.Price < 0m || product.Price > SalesOrderRules.MaxUnitPrice)
        {
            throw new BusinessRuleException($"The price must be from 0 to {SalesOrderRules.MaxUnitPrice:#,0}.");
        }

        if (product.RmsProductId is <= 0)
        {
            throw new BusinessRuleException("A TinapayanRMS product's id is a number above 0. Leave it blank for a product sold from stock.");
        }
    }

    /// <summary>
    /// What a customer pays for one of <paramref name="product"/>: their own price for it among <paramref name="customerPrices"/>,
    /// or the product's price.
    /// </summary>
    public static decimal PriceFor(Product product, IEnumerable<CustomerPrice> customerPrices)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(customerPrices);
        return customerPrices.FirstOrDefault(p => p.ProductId == product.Id)?.Price ?? product.Price;
    }

    /// <summary>The folder the Products list files <paramref name="category"/>'s products in.</summary>
    public static string FolderOf(string? category) => string.IsNullOrWhiteSpace(category) ? Uncategorized : category.Trim();
}
