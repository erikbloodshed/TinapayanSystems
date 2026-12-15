namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// What a purchase order is taxed at (Settings → Taxing Schemes, docs/adr/0042), as inFlow's taxing schemes: a name, the
/// tax's own name and one rate, charged on every line's amount after discount. A supplier names the one its orders start
/// with; an order keeps the tax's name and rate it was saved at. Name unique ignoring case. One a supplier or an order
/// names can't be deleted: it's taken out of use instead.
/// </summary>
public sealed class TaxingScheme
{
    public const int NameMaxLength = 50;
    public const int TaxNameMaxLength = 20;

    /// <summary>The scheme a new database starts with for VAT-registered suppliers.</summary>
    public const int VatId = 1;

    /// <summary>The scheme a new database starts with for suppliers who charge no tax.</summary>
    public const int NoTaxId = 2;

    public int Id { get; set; }

    /// <summary>What it's picked by: "VAT 12%", "No Tax".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>What the tax is called on the order's totals and slip: "VAT".</summary>
    public string TaxName { get; set; } = string.Empty;

    /// <summary>The rate, a percentage from 0 to 100, on every line's amount after discount.</summary>
    public decimal Rate { get; set; }

    /// <summary>Offered on a supplier and an order; one taken out of use keeps its history.</summary>
    public bool IsActive { get; set; } = true;
}
