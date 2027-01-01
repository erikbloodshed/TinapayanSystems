using System.Net.Mail;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>What a customer must hold to be saved, and the code a new one takes.</summary>
public static class CustomerRules
{
    /// <summary>The longest payment terms: a year.</summary>
    public const int MaxPaymentTermsDays = 365;

    /// <summary>
    /// A new customer's code: C- and the next number after the highest such code among <paramref name="codes"/>, from
    /// C-0001. A code of the business's own (JOLLY-MKT) counts for nothing.
    /// </summary>
    public static string NextCode(IEnumerable<string> codes)
    {
        var highest = codes
            .Select(c => c.StartsWith("C-", StringComparison.OrdinalIgnoreCase) && int.TryParse(c.AsSpan(2), out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"C-{highest + 1:0000}";
    }

    public static void EnsureValid(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        Require(customer.Code, Customer.CodeMaxLength, "The customer's code");
        Require(customer.Name, Customer.NameMaxLength, "The customer's name");
        Limit(customer.Tin, Customer.TinMaxLength, "The TIN");
        Limit(customer.BusinessStyle, Customer.NameMaxLength, "The business style");
        Limit(customer.Address, Customer.TextMaxLength, "The address");
        Limit(customer.ContactPerson, Customer.ShortTextMaxLength, "The contact person");
        Limit(customer.Phone, Customer.ShortTextMaxLength, "The phone");
        Limit(customer.Email, Customer.ShortTextMaxLength, "The email");
        Limit(customer.ScPwdIdNumber, Customer.ShortTextMaxLength, "The ID number");
        Limit(customer.Notes, Customer.TextMaxLength, "The notes");

        if (!string.IsNullOrWhiteSpace(customer.Email) && !MailAddress.TryCreate(customer.Email.Trim(), out _))
        {
            throw new BusinessRuleException($"{customer.Email.Trim()} is not an email address.");
        }

        if (customer.WithholdingTaxPercent < 0m || customer.WithholdingTaxPercent > SalesOrderRules.MaxWithholdingTaxPercent)
        {
            throw new BusinessRuleException($"The withholding tax must be from 0 to {SalesOrderRules.MaxWithholdingTaxPercent:0}%.");
        }

        if (customer.PaymentTermsDays is < 0 or > MaxPaymentTermsDays)
        {
            throw new BusinessRuleException($"The payment terms must be from 0 to {MaxPaymentTermsDays} days.");
        }

        if (customer.CreditLimit is < 0m)
        {
            throw new BusinessRuleException("The credit limit cannot be below 0. Leave it blank for no limit.");
        }

        if (customer.ScPwdKind is not null && string.IsNullOrWhiteSpace(customer.ScPwdIdNumber))
        {
            throw new BusinessRuleException("A Senior Citizen or PWD customer needs their card's ID number.");
        }

        if (customer.Prices.Any(p => p.Price < 0m || p.Price > SalesOrderRules.MaxUnitPrice))
        {
            throw new BusinessRuleException($"A customer's price must be from 0 to {SalesOrderRules.MaxUnitPrice:#,0}.");
        }

        if (customer.Prices.GroupBy(p => p.ProductId).Any(g => g.Count() > 1))
        {
            throw new BusinessRuleException("A product can have one price for a customer: remove the second.");
        }
    }

    internal static void Require(string? text, int max, string what)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new BusinessRuleException($"{what} is required.");
        }

        Limit(text, max, what);
    }

    internal static void Limit(string? text, int max, string what)
    {
        if (text is not null && text.Trim().Length > max)
        {
            throw new BusinessRuleException($"{what} can be at most {max} characters.");
        }
    }
}
