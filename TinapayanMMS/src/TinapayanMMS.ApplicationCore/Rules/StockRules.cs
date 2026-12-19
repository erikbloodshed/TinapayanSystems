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

    /// <summary>
    /// One lot going below 0 at its place, as a form lists it in the warning before it posts: "Flour lot L1 at
    /// Warehouse/A1: 10 kg on hand, 10.5 kg going out, leaving -0.5 kg."
    /// </summary>
    public static string BelowZeroLine(string item, string lot, string place, decimal onHand, decimal quantity, string unit) =>
        $"{item} lot {lot} at {place}: {onHand:#,0.####} {unit} on hand, {quantity:#,0.####} {unit} going out, leaving {onHand - quantity:#,0.####} {unit}.";

    /// <summary>
    /// The warning a form puts before its own question where the shop allows negative stock (docs/adr/0022) and what's
    /// typed takes a lot below 0 at its place, from <see cref="BelowZeroLine"/>; empty where nothing does, so the question
    /// is asked as it always is. The clerk answering Yes posts it: the figure is corrected by the receipt that's still to
    /// be typed in, or by a count.
    /// </summary>
    public static string BelowZeroWarning(IReadOnlyList<string> lines) => lines.Count switch
    {
        0 => string.Empty,
        1 => $"This takes stock below 0. {lines[0]}{Environment.NewLine}{Environment.NewLine}",
        _ => $"This takes {lines.Count} lots below 0.{Environment.NewLine}"
            + string.Join(Environment.NewLine, lines) + Environment.NewLine + Environment.NewLine,
    };
}
