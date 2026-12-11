namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A location's sublocations (docs/adr/0022): suggestions, typed a line or a comma at a time. TinapayanHub's.</summary>
public static class LocationRules
{
    /// <summary>
    /// <paramref name="sublocations"/> as they're kept: trimmed, blanks dropped, each once whatever its capitals, in the
    /// order first typed, none longer than its column.
    /// </summary>
    public static List<string> NormalizeSublocations(IEnumerable<string> sublocations)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<string>();
        foreach (var typed in sublocations)
        {
            var name = typed.Trim();
            if (name.Length == 0 || !seen.Add(name))
            {
                continue;
            }

            kept.Add(TextRules.Required(name, Domain.Entities.Sublocation.NameMaxLength, "a sublocation"));
        }

        return kept;
    }

    /// <summary>A sublocation as a line keeps it: trimmed, empty for none.</summary>
    public static string StoredSublocation(string? sublocation) =>
        TextRules.Optional(sublocation, Domain.Entities.Sublocation.NameMaxLength, "a sublocation") ?? string.Empty;
}
