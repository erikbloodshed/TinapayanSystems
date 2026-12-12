using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A supplier as it's kept: its name required and each field trimmed to its column.</summary>
public static class SupplierRules
{
    public const int MaxLeadTimeDays = 365;

    public static void Normalize(Supplier supplier)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        supplier.Name = TextRules.Required(supplier.Name, Supplier.NameMaxLength, "the supplier's name");
        supplier.ContactPerson = TextRules.Optional(supplier.ContactPerson, Supplier.ContactMaxLength, "the contact person");
        supplier.Phone = TextRules.Optional(supplier.Phone, Supplier.PhoneMaxLength, "the phone");
        supplier.Email = TextRules.Optional(supplier.Email, Supplier.EmailMaxLength, "the email");
        supplier.Address = TextRules.Optional(supplier.Address, Supplier.AddressMaxLength, "the address");
        supplier.Tin = TextRules.Optional(supplier.Tin, Supplier.TinMaxLength, "the TIN");
        supplier.Terms = TextRules.Optional(supplier.Terms, Supplier.TermsMaxLength, "the terms");
        supplier.Remarks = TextRules.Optional(supplier.Remarks, Supplier.RemarksMaxLength, "the remarks");
        if (supplier.LeadTimeDays is < 0 or > MaxLeadTimeDays)
        {
            throw new BusinessRuleException($"A lead time is from 0 to {MaxLeadTimeDays} days.");
        }
    }
}
