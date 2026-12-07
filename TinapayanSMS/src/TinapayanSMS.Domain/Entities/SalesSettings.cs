namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// Settings → Sales: the rates a new sales order starts with. One row at most (Id 1); no row is the law's rates as of 2026:
/// 12% VAT, and 20% off for a Senior Citizen or PWD. An order keeps the rates it was made with.
/// </summary>
public sealed class SalesSettings
{
    public const int SingletonId = 1;

    public const decimal DefaultVatPercent = 12m;

    public const decimal DefaultScPwdDiscountPercent = 20m;

    public int Id { get; set; } = SingletonId;

    public decimal VatPercent { get; set; } = DefaultVatPercent;

    public decimal ScPwdDiscountPercent { get; set; } = DefaultScPwdDiscountPercent;

    /// <summary>PostgreSQL's xmin.</summary>
    public uint Version { get; set; }
}
