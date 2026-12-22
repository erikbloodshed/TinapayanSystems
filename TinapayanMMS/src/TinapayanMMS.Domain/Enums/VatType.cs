namespace TinapayanMMS.Domain.Enums;

/// <summary>How a price stands to VAT (docs/adr/0051), kept by name.</summary>
public enum VatType
{
    /// <summary>No VAT is charged on it.</summary>
    NoVat,

    /// <summary>VAT is added on top of it.</summary>
    Exclusive,

    /// <summary>VAT is in it already.</summary>
    Inclusive,
}
