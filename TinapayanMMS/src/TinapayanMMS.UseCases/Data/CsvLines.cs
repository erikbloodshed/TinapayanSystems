using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.UseCases.Data;

/// <summary>One line of an imported file, read by its header's column names, whatever their capitals (TinapayanHub's).</summary>
internal sealed class CsvLine(int number, string[] fields, IReadOnlyDictionary<string, int> columns)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public int Number { get; } = number;

    /// <summary>The column's text, trimmed; null when the file has no such column.</summary>
    public string? Value(string column) =>
        columns.TryGetValue(column, out var index) ? (index < fields.Length ? fields[index].Trim() : string.Empty) : null;

    public string Required(string column) =>
        Value(column) is { Length: > 0 } value ? value : throw new BusinessRuleException($"{column} is empty, or the file has no {column} column.");

    /// <summary>Sets what the column holds, when the file has the column: a column left out of the file changes nothing.</summary>
    public void Apply(string column, Action<string> set)
    {
        if (Value(column) is { } value)
        {
            set(value);
        }
    }

    public static decimal Figure(string column, string text) =>
        decimal.TryParse(text.Trim(), NumberStyles.Number, Invariant, out var value) ? value : throw new BusinessRuleException($"{column} is not a number: {text}.");

    public static decimal? OptionalFigure(string column, string text) => text.Length == 0 ? null : Figure(column, text);

    public static DateOnly? OptionalDay(string column, string text) =>
        text.Length == 0 ? null
        : DateOnly.TryParseExact(text, ["yyyy-MM-dd", "M/d/yyyy", "MMM d, yyyy"], Invariant, DateTimeStyles.None, out var day) ? day
        : throw new BusinessRuleException($"{column} is not a day the application can read: {text}. Write it as 2027-03-01.");

    public static bool YesOrNo(string column, string text) => text.ToUpperInvariant() switch
    {
        "YES" or "Y" or "TRUE" or "1" => true,
        "NO" or "N" or "FALSE" or "0" or "" => false,
        _ => throw new BusinessRuleException($"{column} is Yes or No, not {text}."),
    };
}

/// <summary>Reading and writing the files: the rows under the header row, and figures written plainly.</summary>
internal static class CsvLines
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The file's lines under its header, each numbered as a spreadsheet numbers it (the header is 1).</summary>
    public static IReadOnlyList<CsvLine> Read(string text)
    {
        var rows = CsvFormat.Parse(text.TrimStart('﻿'));
        if (rows.Count < 2)
        {
            throw new BusinessRuleException("The file has no rows to import under its header row.");
        }

        var columns = rows[0].Select((name, index) => (Name: name.Trim(), Index: index))
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Index, StringComparer.OrdinalIgnoreCase);
        return [.. rows.Skip(1).Select((fields, index) => new CsvLine(index + 2, fields, columns))];
    }

    public static string Write(IEnumerable<IEnumerable<string>> rows) =>
        string.Concat(rows.Select(r => CsvFormat.Line(r) + "\r\n"));

    public static string Number(decimal? value) => value?.ToString("0.############", Invariant) ?? string.Empty;

    public static string Day(DateOnly? day) => day?.ToString("yyyy-MM-dd", Invariant) ?? string.Empty;

    public static string YesOrNo(bool value) => value ? "Yes" : "No";

    /// <summary>Takes each line on its own: one that's refused is listed with its line number, and the rest go ahead.</summary>
    public static async Task<ImportResult> EachLineAsync(IReadOnlyList<CsvLine> lines, Func<CsvLine, Task<bool>> import)
    {
        var (added, updated) = (0, 0);
        List<string> problems = [];
        foreach (var line in lines)
        {
            try
            {
                if (await import(line))
                {
                    added++;
                }
                else
                {
                    updated++;
                }
            }
            catch (BusinessRuleException ex)
            {
                problems.Add($"Line {line.Number}: {ex.Message}");
            }
        }

        return new ImportResult(added, updated, problems);
    }
}
