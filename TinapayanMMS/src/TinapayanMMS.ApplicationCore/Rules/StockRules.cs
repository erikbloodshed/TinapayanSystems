namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>How a lot stands against its expiry, as the stock views colour it (docs/adr/0023).</summary>
public enum ExpiryState
{
    /// <summary>No expiry, or more than the near-expiry days off.</summary>
    Fine,

    /// <summary>Within the near-expiry days (Settings → Stock and Purchasing): orange.</summary>
    Near,

    /// <summary>Past its date: red, and never released.</summary>
    Expired,
}

/// <summary>Stock's rules that need no database: a lot's expiry state, and a receipt line's suggested expiry.</summary>
public static class StockRules
{
    public static ExpiryState StateOf(DateOnly? expiry, DateOnly today, int nearExpiryDays) => expiry switch
    {
        null => ExpiryState.Fine,
        { } date when date < today => ExpiryState.Expired,
        { } date when date <= today.AddDays(nearExpiryDays) => ExpiryState.Near,
        _ => ExpiryState.Fine,
    };

    /// <summary>The expiry a lot received on <paramref name="receivedOn"/> suggests from the item's shelf life; none without one.</summary>
    public static DateOnly? SuggestedExpiry(DateOnly receivedOn, int? shelfLifeDays) => shelfLifeDays is { } days ? receivedOn.AddDays(days) : null;

    /// <summary>What a level going down by <paramref name="quantity"/> refuses, naming the item, lot and place.</summary>
    public static string ShortText(string item, string lot, string place, decimal onHand, decimal quantity, string unit) =>
        $"Only {onHand:#,0.####} {unit} of {item} lot {lot} is at {place}, short of the {quantity:#,0.####} {unit} it would take.";
}
