using System.Text;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// Comma-separated values as Excel writes and reads them: fields in quotes when they hold a comma, a quote or a line
/// break (TinapayanHub's).
/// </summary>
public static class CsvFormat
{
    /// <summary>A field, in quotes when it needs them, with its own quotes doubled.</summary>
    public static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : field;

    public static string Line(IEnumerable<string> fields) => string.Join(",", fields.Select(Quote));

    /// <summary>The rows of CSV text, each a list of fields. Quoted fields may hold commas, quotes and line breaks; blank lines are skipped.</summary>
    public static IReadOnlyList<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                EndRow();
            }
            else
            {
                field.Append(c);
            }
        }

        EndRow();
        return rows;

        void EndRow()
        {
            fields.Add(field.ToString());
            field.Clear();
            if (fields.Count > 1 || fields[0].Length > 0)
            {
                rows.Add([.. fields]);
            }

            fields.Clear();
        }
    }
}
