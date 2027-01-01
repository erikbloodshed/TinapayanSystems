namespace TinapayanSMS.Domain.Enums;

/// <summary>
/// How VAT applies to a customer's purchases: Regular (VATable sales, VAT included in the price), ZeroRated (a sale at 0%,
/// such as to a PEZA-registered enterprise: the price without its VAT) or Exempt (a VAT-exempt buyer: the price without its
/// VAT, recorded as VAT-exempt sales). A product that isn't VATable is VAT-exempt sales whoever purchases it.
/// </summary>
public enum VatTreatment
{
    Regular,
    ZeroRated,
    Exempt,
}
