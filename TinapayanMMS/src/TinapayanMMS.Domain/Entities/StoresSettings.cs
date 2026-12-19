namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// The warehouse's own settings (Settings → Stock and Purchasing): how many days before its expiry a lot shows as near (docs/adr/0023),
/// which of a lot's fields a purchase order's Receive tab asks for, and whether a posting may take stock below 0 (docs/adr/0022).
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

    /// <summary>
    /// A release, transfer, wastage, return, adjustment or count may take a lot's level below 0 at its place, for stock
    /// that's come but whose receipt isn't typed in yet; off, StockPoster refuses it (docs/adr/0022). Off as a new shop starts.
    /// </summary>
    public bool AllowsNegativeStock { get; set; }
}
