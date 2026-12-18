namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// The warehouse's own settings (Settings → Stock and Purchasing): how many days before its expiry a lot shows as near (docs/adr/0023),
/// and which of a lot's fields a purchase order's Receive tab asks for.
/// One row at most (<see cref="SingletonId"/>); none reads as the defaults.
/// </summary>
public sealed class StoresSettings
{
    public const int SingletonId = 1;
    public const int DefaultNearExpiryDays = 30;

    public int Id { get; set; } = SingletonId;

    /// <summary>A lot expiring within this many days shows in orange, and on the Expiring report.</summary>
    public int NearExpiryDays { get; set; } = DefaultNearExpiryDays;

    /// <summary>The Receive tab shows a Lot column: off, each lot is named after its RR and line.</summary>
    public bool ReceivesLot { get; set; } = true;

    /// <summary>The Receive tab shows an Expiry column: off, an expiring item's lot takes the expiry its shelf life suggests.</summary>
    public bool ReceivesExpiry { get; set; } = true;

    /// <summary>The Receive tab shows a Sublocation column: off, a lot goes to its item's own sublocation at its location, or none.</summary>
    public bool ReceivesSublocation { get; set; } = true;

    /// <summary>The Receive tab shows a temperature (°C) column: off, none is taken.</summary>
    public bool ReceivesTemperature { get; set; } = true;
}
