namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>Stock's rules that need no database: what a level going short says (docs/adr/0022), by place (docs/adr/0049).</summary>
public static class StockRules
{
    /// <summary>What a level going down by <paramref name="quantity"/> refuses, naming the item and place.</summary>
    public static string ShortText(string item, string place, decimal onHand, decimal quantity, string unit) =>
        $"Only {onHand:#,0.####} {unit} of {item} is at {place}, short of the {quantity:#,0.####} {unit} it would take.";

    /// <summary>
    /// One place going below 0, as a form lists it in the warning before it posts: "Flour at Warehouse/A1: 10 kg on hand,
    /// 10.5 kg going out, leaving -0.5 kg."
    /// </summary>
    public static string BelowZeroLine(string item, string place, decimal onHand, decimal quantity, string unit) =>
        $"{item} at {place}: {onHand:#,0.####} {unit} on hand, {quantity:#,0.####} {unit} going out, leaving {onHand - quantity:#,0.####} {unit}.";

    /// <summary>
    /// The warning a form puts before its own question where the business allows negative stock (docs/adr/0022) and what's
    /// typed takes an item below 0 at a place, from <see cref="BelowZeroLine"/>; empty where nothing does, so the question
    /// is asked as it always is. The clerk answering Yes posts it: the figure is corrected by the receipt that's still to
    /// be typed in, or by a count.
    /// </summary>
    public static string BelowZeroWarning(IReadOnlyList<string> lines) => lines.Count switch
    {
        0 => string.Empty,
        1 => $"This takes stock below 0. {lines[0]}{Environment.NewLine}{Environment.NewLine}",
        _ => $"This takes {lines.Count} places below 0.{Environment.NewLine}"
            + string.Join(Environment.NewLine, lines) + Environment.NewLine + Environment.NewLine,
    };
}
