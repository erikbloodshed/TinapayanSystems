namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// The warehouse's own settings (Settings → Stock and Purchasing): whether a purchase order's Receive tab, a return's
/// lines and an item's Storage table ask for a sublocation (docs/adr/0049), and whether a posting may take stock below 0
/// (docs/adr/0022).
/// One row at most (<see cref="SingletonId"/>); none reads as the defaults.
/// </summary>
public sealed class StoresSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    /// <summary>
    /// The Receive tab, a return's lines and an item's Storage table show a Sublocation column: off, what comes goes to its
    /// item's own sublocation at its location, or none. Off as a new business starts.
    /// </summary>
    public bool ReceivesSublocation { get; set; }

    /// <summary>
    /// A material transfer, stock transfer, wastage, return, adjustment or count may take an item's level below 0 at its place, for stock
    /// that's come but whose receipt isn't typed in yet; off, StockPoster refuses it (docs/adr/0022). Off as a new business starts.
    /// </summary>
    public bool AllowsNegativeStock { get; set; }
}
