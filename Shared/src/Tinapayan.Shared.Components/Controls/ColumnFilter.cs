namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// What a column of a <see cref="LineGrid{TRow}"/> is filtered by: only the lines with a value that's ticked, or with the text
/// searched for in theirs. By the text itself, not by the values that had it: a line that comes later with it shows too.
/// </summary>
/// <param name="Ticked">The values ticked, as the column's cells show them; "" for an empty one.</param>
/// <param name="Text">The text searched for; "" for none.</param>
public sealed record ColumnFilter(IReadOnlySet<string> Ticked, string Text = "")
{
    /// <summary>No filter: every line shows.</summary>
    public static ColumnFilter None { get; } = new(new HashSet<string>());

    public bool LeavesLinesOut => Ticked.Count > 0 || Text.Length > 0;

    public bool Shows(string value) => Ticked.Contains(value) || (Text.Length > 0 && IsFoundBy(Text, value));

    /// <summary>Whether a search for <paramref name="text"/> finds a value, as the filter's list names it.</summary>
    public static bool IsFoundBy(string text, string value) => LabelOf(value).Contains(text, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>A value as the filter's list names it.</summary>
    public static string LabelOf(string value) => value.Length == 0 ? "(Blanks)" : value;
}
