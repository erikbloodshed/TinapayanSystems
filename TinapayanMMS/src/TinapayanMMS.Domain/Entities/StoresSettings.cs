namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// The warehouse's own settings (Settings → Stock and Purchasing): how many days before its expiry a lot shows as near (docs/adr/0023).
/// One row at most (<see cref="SingletonId"/>); none reads as the defaults.
/// </summary>
public sealed class StoresSettings
{
    public const int SingletonId = 1;
    public const int DefaultNearExpiryDays = 30;
    public const decimal DefaultTaxRate = 12m;

    public int Id { get; set; } = SingletonId;

    /// <summary>A lot expiring within this many days shows in orange, and on the Expiring report.</summary>
    public int NearExpiryDays { get; set; } = DefaultNearExpiryDays;

    /// <summary>The VAT rate, a percentage, a purchase order's taxed lines are charged (docs/adr/0027).</summary>
    public decimal TaxRate { get; set; } = DefaultTaxRate;
}
